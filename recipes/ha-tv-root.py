#!/usr/bin/env python3
"""Run a root command on the Samsung TV through the debug menu, speaking the SDB protocol directly.

Needs only the Python standard library, so it runs inside Home Assistant's container.
The TV must be in developer mode with this machine's IP as "Host PC IP".
In Home Assistant: copy it to /config/belair/ and add shell_commands such as
  tv_cut_collect: "python3 /config/belair/ha-tv-root.py auto cut"
  tv_block_upgrade: "python3 /config/belair/ha-tv-root.py auto block"

  ha-tv-root.py HOST run "<command>"      one command (no '#' or newline, about 120 characters at most)
  ha-tv-root.py HOST script FILE          a longer shell script, sent in chunks then run with sh
  ha-tv-root.py HOST cut                  stop and mask the Samsung collection services again
  ha-tv-root.py HOST block                block the Tizen OS upgrade again (SWU apps disabled, auto-upgrade units masked)

HOST may be "auto". If HOST does not answer, the TV's address is looked up again: the last one that worked,
the host of Home Assistant's Samsung TV integration, then a scan of the local /24 for the SDB port.
"""
import base64, concurrent.futures, ipaddress, json, os, socket, struct, sys, time

A_CNXN, A_OPEN, A_OKAY, A_CLSE, A_WRTE = (int.from_bytes(c, "little") for c in (b"CNXN", b"OPEN", b"OKAY", b"CLSE", b"WRTE"))
VERSION, MAXDATA = 0x00100000, 0x40000
# Samsung collection services that have no stop file: after a full reboot they start again; mask them until the next one.
CUT_UNITS = ("org.tizen.tv.sp-kpi issue_report_agent adagent-service contents-ui-detector-service contents-recognition-service "
             "screen-analysis-service-manager pisa-service com.samsung.tv.context-aware-service org.tizen.voice-app bms "
             "slive-provider-daemon com.samsung.tv.ai-interpreter-service")
# Tizen OS upgrade: the SWU apps stay disabled across reboots, the auto-upgrade units are masked in /run only.
BLOCK = r"""DB=/opt/dbspace/.pkgmgr_parser.db
for id in org.tizen.tv.swu org.tizen.tv.swu-update-details; do
 [ "$(sqlite3 -readonly $DB "select app_disable from package_app_info where app_id='$id'")" = true ] || pkgcmd -D -t app -n $id --global >/dev/null 2>&1
 echo "$id disabled=$(sqlite3 -readonly $DB "select app_disable from package_app_info where app_id='$id'")"
done
for p in $(ps -eo pid,args | grep -E 'SWUMainApp|SWUUpdateDetails' | grep -v grep | awk '{print $1}'); do kill $p; done
for u in swu-auto-upgrade.path swu-auto-upgrade.timer swu-auto-upgrade.service; do
 [ "$(readlink /run/systemd/system/$u)" = /dev/null ] || systemctl mask --runtime --now $u >/dev/null 2>&1
 echo "$u $(systemctl is-active $u) $(readlink /run/systemd/system/$u)"
done
pidof SWUAutoUpgrade >/dev/null && echo "SWUAutoUpgrade running" || echo "SWUAutoUpgrade off"
"""
CUT = ("for u in %s; do systemctl mask --runtime --now $u.service >/dev/null 2>&1; "
       "echo \"$u $(systemctl is-active $u.service)\"; done\n" % CUT_UNITS)


def packet(cmd, a0, a1, data=b""):
    return struct.pack("<6I", cmd, a0, a1, len(data), sum(data) & 0xFFFFFFFF, cmd ^ 0xFFFFFFFF) + data


HERE = os.path.dirname(os.path.abspath(__file__))
LAST_HOST = os.path.join(HERE, "tv-host.txt")
PORT = 26101


def candidates(host):
    seen = []
    if host != "auto":
        seen.append(host)
    try:
        seen.append(open(LAST_HOST).read().strip())
    except OSError:
        pass
    try:
        entries = json.load(open(os.path.join(HERE, "..", ".storage", "core.config_entries")))["data"]["entries"]
        seen += [e["data"]["host"] for e in entries if e.get("domain") == "samsungtv" and e.get("data", {}).get("host")]
    except (OSError, ValueError, KeyError):
        pass
    return [h for i, h in enumerate(seen) if h and h not in seen[:i]]


def scan():
    probe = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        probe.connect(("192.0.2.1", 9))
        me = probe.getsockname()[0]
    finally:
        probe.close()

    def answers(ip):
        try:
            socket.create_connection((ip, PORT), timeout=1).close()
            return ip
        except OSError:
            return None

    hosts = [str(ip) for ip in ipaddress.ip_network(me + "/24", strict=False).hosts() if str(ip) != me]
    with concurrent.futures.ThreadPoolExecutor(64) as pool:
        return [ip for ip in pool.map(answers, hosts) if ip]


def connect(host):
    tried = candidates(host)
    for ip in tried + [ip for ip in scan() if ip not in tried]:
        try:
            sock = socket.create_connection((ip, PORT), timeout=5)
        except OSError:
            continue
        if ip != host:
            print("TV found at %s" % ip, file=sys.stderr)
        try:
            with open(LAST_HOST, "w") as f:
                f.write(ip)
        except OSError:
            pass
        return sock
    raise ConnectionError("TV not found (tried %s and a scan of the local network)" % ", ".join(tried))


class Link:
    def __init__(self, host, timeout=25):
        self.sock = connect(host)
        self.sock.settimeout(timeout)
        self.buf = b""

    def read(self):
        while len(self.buf) < 24:
            self._fill()
        cmd, a0, a1, n, _, _ = struct.unpack("<6I", self.buf[:24])
        while len(self.buf) < 24 + n:
            self._fill()
        data, self.buf = self.buf[24:24 + n], self.buf[24 + n:]
        return cmd, a0, a1, data

    def _fill(self):
        chunk = self.sock.recv(65536)
        if not chunk:
            raise ConnectionError("TV closed the connection")
        self.buf += chunk

    def send(self, *args):
        self.sock.sendall(packet(*args))


def menu_session(host, tasks):
    """Open the debug menu, reach the root task prompt and run each task line; return the raw output."""
    link = Link(host)
    link.send(A_CNXN, VERSION, MAXDATA, b"host::\x00")
    while link.read()[0] != A_CNXN:
        pass
    local = 1
    link.send(A_OPEN, local, 0, b"shell:0 hyperuart_vddebugmenu\x00")
    remote = None
    while remote is None:
        cmd, a0, a1, data = link.read()
        if cmd == A_OKAY:
            remote = a0
        elif cmd == A_CLSE:
            raise ConnectionError("debug menu refused")
    # The menu reads its input in pieces: send one step per second, and on 2104 firmware each task choice
    # together with its task line.
    steps = ["20089999", "94", "7"] + ["1\nx;%s;#" % t for t in tasks] + ["99", "99", "99"]
    out = b""
    link.sock.settimeout(1)
    for step in steps:
        link.send(A_WRTE, local, remote, (step + "\n").encode())
        end = time.time() + 1
        while time.time() < end:
            try:
                cmd, a0, a1, data = link.read()
            except socket.timeout:
                continue
            if cmd == A_WRTE:
                out += data
                link.send(A_OKAY, local, remote)
        if b"TVROOTDONE" in out:
            break
    link.sock.settimeout(5)
    deadline = time.time() + 60
    while b"TVROOTDONE" not in out and time.time() < deadline:
        try:
            cmd, a0, a1, data = link.read()
        except (socket.timeout, ConnectionError):
            break
        if cmd == A_WRTE:
            out += data
            link.send(A_OKAY, local, remote)
            if b"TVROOTDONE" in out:
                break
        elif cmd == A_CLSE:
            break
    try:
        link.send(A_CLSE, local, remote)
        link.sock.close()
    except OSError:
        pass
    return out.decode("utf-8", "replace").replace("\r", "")


def between(text):
    lines, keep, res = text.split("\n"), False, []
    for line in lines:
        if line.strip() == "TVROOTBEGIN":
            keep = True
            continue
        if line.strip() == "TVROOTEND":
            keep = False
            continue
        if keep and line.strip() != "99":
            res.append(line)
    return "\n".join(res)


def run(host, command):
    raw = menu_session(host, ["pkill -f dlogd_sdb", "echo TVROOTBEGIN;%s;echo;echo TVROOTEND;echo TVROOTDONE" % command])
    return between(raw)


def script(host, path=None, text=None):
    data = base64.b64encode(text.encode() if text is not None else open(path, "rb").read()).decode()
    target = "/tmp/belair-ha-task"
    tasks = ["pkill -f dlogd_sdb", "rm -f %s.b64" % target]
    tasks += ["echo %s>>%s.b64" % (data[i:i + 88], target) for i in range(0, len(data), 88)]
    tasks.append("echo TVROOTBEGIN;base64 -d %s.b64|sh;echo;echo TVROOTEND;rm -f %s.b64;echo TVROOTDONE" % (target, target))
    return between(menu_session(host, tasks))


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    host, action = sys.argv[1], sys.argv[2]
    if action == "run":
        print(run(host, sys.argv[3]))
    elif action == "script":
        print(script(host, sys.argv[3]))
    elif action == "cut":
        print(script(host, text=CUT))
    elif action == "block":
        print(script(host, text=BLOCK))
    else:
        sys.exit(__doc__)
