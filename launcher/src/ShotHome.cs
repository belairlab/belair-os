using System;
using System.IO;
using Tizen.Applications;
using Tizen.NUI;

// Screenshots asked by the helper (see ShotHelper.cs): "begin" remembers what was on screen, "cap:<file>" renders the
// Home window offscreen into the helper's shared/trusted folder (Home has no network access), "restore" puts the
// screen back: the same page, or the TV input when Home was not in front.
public sealed partial class QuietHome {
 bool shotSession,shotWasPaused;int shotPage;Capture shotCap;
 const string shotHelperDir="/opt/usr/home/owner/apps_rw/com.samsung.tv.quicklaunch/shared/trusted/shots/";

 // true when the message was a screenshot command that needs nothing else
 bool ShotMessage(AppControlReceivedEventArgs e){
  string shot;if(!e.ReceivedAppControl.ExtraData.TryGet("quiet_shot",out shot)||shot==null)return false;
  string caller="";try{caller=e.ReceivedAppControl.CallerApplicationId??"";}catch{}
  if(caller!="com.samsung.tv.quicklaunch")return true;
  if(shot=="begin"){if(!shotSession){shotSession=true;shotWasPaused=isPaused;shotPage=page;}return false;}
  if(shot=="restore"){ShotRestore();return true;}
  if(shot.StartsWith("cap:")){ShotCapture(shot.Substring(4),true);return true;}
  return true;
 }

 void ShotCapture(string file,bool first){
  if(!file.StartsWith(shotHelperDir)&&!file.StartsWith(SharedTrustedDir())||file.Contains("..")){ShotReply("fail:path");return;}
  try{
   try{shotCap?.Dispose();}catch{}
   var cap=new Capture();shotCap=cap;
   cap.Finished+=(s,a)=>{
    if(a.Success&&File.Exists(file)){ShotReply("ok:"+file);return;}
    // the helper's folder was not writable: try Home's own shared/trusted, which the helper can read
    string own=SharedTrustedDir();if(first&&own!="")ShotCapture(own+"shot-home.png",false);else ShotReply("fail:capture");
   };
   var size=Window.Default.WindowSize;
   cap.Start(Window.Default.GetDefaultLayer(),new Size(size.Width,size.Height),file,new Color(0,0,0,1));
  }catch(Exception x){ShotReply("fail:"+x.GetType().Name);}
 }

 string SharedTrustedDir(){try{string d=DirectoryInfo.SharedTrusted;return string.IsNullOrEmpty(d)?"":d.EndsWith("/")?d:d+"/";}catch{return "";}}

 void ShotRestore(){
  if(!shotSession)return;shotSession=false;
  if(shotWasPaused){int n;if(vconf_get_int("memory/system/source_type",out n)==0&&n>=0)SelectSource(n);return;}
  CloseBrief(false);CloseOverlays();page=shotPage;homeShelf=0;area=1;selected=0;BuildPage();
 }

 static void ShotReply(string answer){
  IntPtr c;if(app_control_create(out c)!=0)return;
  try{int r=app_control_set_app_id(c,"com.samsung.tv.quicklaunch");if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_shot_done",answer);if(r==0)app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);}
  finally{app_control_destroy(c);}
 }
}
