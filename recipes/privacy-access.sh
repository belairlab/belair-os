#!/bin/sh
# Lets BelAir OS's helper manage Samsung's stop files: the folder becomes "User" (apps may create files there)
# and the existing stop files take the helper's label (it may read and remove them). Backup + restore script first.
set -e
D=/opt/usr/share/systemd/system; B=/opt/usr/share/quiet-tizen-backups/privacy-01; Q=User::Pkg::com.samsung.tv.quicklaunch
mkdir -p $B
if [ ! -f $B/labels-before.txt ]; then chsmack $D $D/* > $B/labels-before.txt 2>&1 || true; ls -la $D > $B/ls-before.txt; fi
[ -f $B/owner-before.txt ] || stat -c '%u:%g %a %n' $D $D/* > $B/owner-before.txt
cat > $B/restore.sh <<R
#!/bin/sh
chown 0:0 $D
chsmack -a _ $D
for f in $D/*; do [ -e "\$f" ] && chsmack -a User "\$f"; done
chsmack $D $D/*
R
chmod 755 $B/restore.sh
chsmack -a User $D
chown 5001 $D
for f in $D/*; do [ -e "$f" ] && chsmack -a $Q "$f"; done
echo "== after"; chsmack $D $D/*; stat -c '%u:%g %a %n' $D
echo "== backup"; cat $B/labels-before.txt $B/owner-before.txt; cat $B/restore.sh
