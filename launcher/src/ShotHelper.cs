using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Capture = Tizen.NUI.Capture;
using System.Threading.Tasks;
using Tizen.NUI;

// Screenshots without root: Home Assistant fires the event "belair_shot" {url, do, wait, restore}. The helper sets the
// screen up ("do": show:<page> for Home, panel:<arg> for the panel, notice:<title>|<text>|<icon> for a card), waits,
// renders Home and its own visible windows offscreen with NUI Capture, and PUTs the PNGs plus a manifest to "url"
// (a machine on the local network only). Home has no network access, so it writes its picture into shared/trusted.
public sealed partial class QuickLaunch {
 static readonly ConcurrentQueue<string[]> pendingShot=new ConcurrentQueue<string[]>();
 const string shotHomeId="com.samsung.tv.bixby-promotion";
 static readonly Regex shotUrlOk=new Regex(@"^http://(10\.\d{1,3}\.\d{1,3}\.\d{1,3}|192\.168\.\d{1,3}\.\d{1,3}|172\.(1[6-9]|2\d|3[01])\.\d{1,3}\.\d{1,3})(:\d{1,5})?(/[A-Za-z0-9_\-./]*)?$");
 bool shotSession,shotPanelBefore,shotHomeBegun,shotBusy,shotWithHome,shotRestore;
 string shotUrl,shotHomeFile,shotState;int shotWaiting;
 readonly List<string[]> shotParts=new List<string[]>();
 readonly List<Capture> shotCaps=new List<Capture>();
 Tizen.NUI.Timer shotTimer,shotDeadline;DateTime shotStart;

 [DllImport("libcapi-appfw-app-manager.so.0")] static extern int app_manager_get_app_context(string appId,out IntPtr ctx);
 [DllImport("libcapi-appfw-app-manager.so.0")] static extern int app_context_get_app_state(IntPtr ctx,out int state);
 [DllImport("libcapi-appfw-app-manager.so.0")] static extern int app_context_destroy(IntPtr ctx);
 // 1 = foreground, 2 = background, -1 = unknown
 static int HomeAppState(){
  try{IntPtr c;if(app_manager_get_app_context(shotHomeId,out c)!=0||c==IntPtr.Zero)return -1;
   try{int s;return app_context_get_app_state(c,out s)==0?s:-1;}finally{app_context_destroy(c);}}
  catch{return -1;}
 }

 static void QueueShot(System.Text.Json.JsonElement d){
  string Any(string k)=>d.ValueKind==System.Text.Json.JsonValueKind.Object&&d.TryGetProperty(k,out var v)?(v.ValueKind==System.Text.Json.JsonValueKind.String?v.GetString()??"":v.ToString().ToLowerInvariant()):"";
  pendingShot.Enqueue(new[]{Any("url"),Any("do"),Any("wait"),Any("restore")});
 }

 void StartShot(string[] r){
  string url=r[0]??"",steps=r[1]??"";int wait;if(!int.TryParse(r[2],out wait))wait=1500;wait=Math.Max(100,Math.Min(15000,wait));
  bool restore=r[3]=="true"||r[3]=="1";
  if(steps.Trim()=="restore"){ShotRestore();return;}
  if(shotBusy){Tlog("shot busy");return;}
  if(!shotUrlOk.IsMatch(url)){Tlog("shot refused url");return;}
  shotStart=DateTime.UtcNow;
  if(!shotSession){shotSession=true;shotPanelBefore=panelWin!=null;shotHomeBegun=false;}
  shotBusy=true;shotUrl=url.TrimEnd('/');shotRestore=restore;
  int hs=HomeAppState();bool home=hs==1;
  foreach(var raw in steps.Split(';')){
   string s=raw.Trim();if(s=="")continue;
   try{
    if(s.StartsWith("show:")){HomeShotMessage("begin",s);shotHomeBegun=true;home=true;}
    else if(s=="home")home=true;
    else if(s=="nohome")home=false;
    else if(s.StartsWith("panel:"))ShowPanelRecipe(s.Substring(6));
    else if(s.StartsWith("notice:")){var p=s.Substring(7).Split('|');int secs;Notice(p[0],p.Length>1?p[1]:"",p.Length>2&&p[2]!=""?p[2]:"info",p.Length>3&&int.TryParse(p[3],out secs)?secs:20);}
   }catch(Exception x){Tlog("shot step "+s+" "+x.GetType().Name);}
  }
  shotWithHome=home;shotState="home_state="+hs;
  Tlog("shot "+steps+" wait="+wait+" home="+home+" ("+hs+")");
  shotTimer?.Stop();shotTimer=new Tizen.NUI.Timer((uint)wait);shotTimer.Tick+=(o,e)=>{shotTimer=null;ShotCapture();return false;};shotTimer.Start();
 }

 void ShotCapture(){
  shotParts.Clear();foreach(var c in shotCaps)try{c.Dispose();}catch{}shotCaps.Clear();shotWaiting=1;
  var wins=new[]{("panel",panelWin),("mini",miniWin),("assist",assistWin),("toast",toast),("banner",banner)};
  foreach(var (name,w) in wins){
   if(w==null)continue;
   try{if(!w.IsVisible())continue;}catch{continue;}
   try{
    var pos=w.WindowPosition;var size=w.WindowSize;string file="/tmp/belair-shot-"+name+".png";try{File.Delete(file);}catch{}
    var part=new[]{name,pos.X.ToString(),pos.Y.ToString(),size.Width.ToString(),size.Height.ToString(),""};
    var cap=new Capture();shotCaps.Add(cap);
    cap.Finished+=(s,e)=>{if(e.Success&&File.Exists(file))part[5]=file;shotParts.Add(part);ShotPartDone();};
    cap.Start(w.GetDefaultLayer(),new Size(size.Width,size.Height),file,new Color(0,0,0,0));shotWaiting++;
   }catch(Exception x){Tlog("shot "+name+" "+x.GetType().Name+" "+x.Message);}
  }
  if(shotWithHome){
   string dir=System.IO.Path.Combine(string.IsNullOrEmpty(sharedRoot)?"/opt/usr/home/owner/apps_rw/com.samsung.tv.quicklaunch/shared/trusted/":sharedRoot,"shots");
   try{Directory.CreateDirectory(dir);shotHomeFile=System.IO.Path.Combine(dir,"home.png");if(File.Exists(shotHomeFile))File.Delete(shotHomeFile);}catch(Exception x){Tlog("shot dir "+x.Message);}
   shotWaiting++;HomeShotMessage("cap:"+shotHomeFile,null);
  }
  shotDeadline?.Stop();shotDeadline=new Tizen.NUI.Timer(9000);shotDeadline.Tick+=(o,e)=>{shotDeadline=null;if(shotBusy){Tlog("shot deadline");shotWaiting=1;ShotPartDone();}return false;};shotDeadline.Start();
  ShotPartDone();
 }

 // Home's answer: "ok:<file>" or "fail:<reason>"
 void HomeShotDone(string answer){
  if(!shotBusy||!shotWithHome)return;
  string file=answer.StartsWith("ok:")?answer.Substring(3):"";
  bool inside=file.StartsWith("/opt/usr/home/owner/apps_rw/com.samsung.tv.quicklaunch/shared/trusted/shots/")||file.StartsWith("/opt/usr/home/owner/apps_rw/com.samsung.tv.bixby-promotion/shared/trusted/");
  if(!inside||file.Contains(".."))file="";else shotState+=" home_file="+(file.Contains("bixby")?"home":"helper");
  if(file=="")shotState+=" home="+answer;
  shotParts.Insert(0,new[]{"home","0","0","1920","1080",file});ShotPartDone();
 }

 void ShotPartDone(){
  if(--shotWaiting>0||!shotBusy)return;
  shotDeadline?.Stop();shotDeadline=null;
  var parts=new List<(string[] p,byte[] png)>();
  foreach(var p in shotParts){byte[] b=null;if(p[5]!="")try{b=File.ReadAllBytes(p[5]);File.Delete(p[5]);}catch{}parts.Add((p,b));}
  string url=shotUrl;long ms=(long)(DateTime.UtcNow-shotStart).TotalMilliseconds;string state=shotState;
  shotBusy=false;if(shotRestore)ShotRestore();
  Task.Run(()=>{
   try{using(var http=new HttpClient{Timeout=TimeSpan.FromSeconds(20)}){
    var sb=new StringBuilder("{\"ms\":"+ms+",\"state\":\""+state.Replace("\"","'")+"\",\"windows\":[");bool first=true;
    foreach(var (p,png) in parts){
     if(png!=null)http.PutAsync(url+"/"+p[0]+".png",new ByteArrayContent(png)).GetAwaiter().GetResult();
     sb.Append((first?"":",")+"{\"name\":\""+p[0]+"\",\"x\":"+p[1]+",\"y\":"+p[2]+",\"w\":"+p[3]+",\"h\":"+p[4]+",\"ok\":"+(png!=null?"true":"false")+"}");first=false;
    }
    sb.Append("]}");
    http.PutAsync(url+"/manifest.json",new StringContent(sb.ToString(),Encoding.UTF8,"application/json")).GetAwaiter().GetResult();
    Tlog("shot sent "+parts.Count+" in "+ms+"ms");
   }}catch(Exception x){Tlog("shot upload "+x.GetType().Name+" "+x.Message);}
  });
 }

 // Put the screen back: close the panel if the session opened it, and Home goes back to its page or to the TV input.
 void ShotRestore(){
  if(!shotSession)return;shotSession=false;
  try{if(!shotPanelBefore&&panelWin!=null)ClosePanel();}catch{}
  if(shotHomeBegun)HomeShotMessage("restore",null);
  Tlog("shot restore");
 }

 static void HomeShotMessage(string shot,string page){
  IntPtr c;if(app_control_create(out c)!=0)return;
  try{int r=app_control_set_app_id(c,shotHomeId);if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_shot",shot);if(r==0&&page!=null)r=app_control_add_extra_data(c,"quiet_page",page);
   if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);if(r!=0)Tlog("shot msg rc="+r);}
  finally{app_control_destroy(c);}
 }
}
