using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;

// Live picture and sound of the current input inside a frame of the page, the way Samsung's own Home plays the source
// in its tiles: a FLUX VideoCanvasView marks where the video goes and, given a TVWindowControlAPI as its player, keeps
// the video geometry in step with the view; an exclusive AV session is opened, the input is set as this app's preview
// source, the main video is attached to this window's resource id, and video and sound are unmuted (the TV mutes them while an app is in front).
// The TV service answers through the main loop, so its calls run one after another on a worker thread; it returns 1
// on success. Reached by reflection, so the build needs no Samsung assembly; any failure leaves the page as it was.
sealed class LiveTv
{
 public const string LogFile="/tmp/belair-live.txt";
 Assembly tvs,flux;object main,av,player;View canvas;bool attached,videoMuted;readonly System.Collections.Generic.Dictionary<string,uint> hints=new System.Collections.Generic.Dictionary<string,uint>();Task queue=Task.CompletedTask;
 public bool Attached=>attached;
 public static void Log(string s){try{var f=new FileInfo(LogFile);if(f.Exists&&f.Length>20000)f.Delete();File.AppendAllText(LogFile,DateTime.Now.ToString("HH:mm:ss ")+s+"\n");}catch{}}
 static string Err(Exception x){while(x is TargetInvocationException&&x.InnerException!=null)x=x.InnerException;return x.GetType().Name+": "+x.Message;}

 static object Call(object target,string name,params object[] args)
 {
  bool isStatic=target is Type;var t=isStatic?(Type)target:target.GetType();
  var methods=isStatic?t.GetMethods(BindingFlags.Public|BindingFlags.Static):t.GetInterfaces().SelectMany(i=>i.GetMethods()).Concat(t.GetMethods());
  return methods.First(mi=>mi.Name==name&&mi.GetParameters().Length==args.Length).Invoke(isStatic?null:target,args);
 }
 bool Load()
 {
  if(main!=null)return true;
  try{tvs=Assembly.Load("Tizen.TV.Broadcast.TVService");flux=Assembly.Load("Tizen.TV.FLUX");main=Enum.ToObject(tvs.GetType("Tizen.TV.Broadcast.TVService.Types.Profile",true),1);return true;}
  catch(Exception e){Log("load "+Err(e));return false;}
 }
 object Create(string what)
 {
  var api=tvs.GetType("Tizen.TV.Broadcast.TVService.TVServiceAPI",true);
  return api.GetMethod(what).Invoke(api.GetMethod("Instance").Invoke(null,null),new object[]{main,(ushort)0});
 }
 int SetXWindow(uint id){var video=Create("CreateVideoControl");try{return (int)Call(video,"SetXWindow",id);}finally{(video as IDisposable)?.Dispose();}}
 // Asks the TV service to keep playing the input as a preview (source -1 stops it), as Samsung's tiles do. The service
 // only feeds a preview to the system Home, so the request names it (the owner's choice, 2026-12-04).
 const string PreviewOwner="com.samsung.tv.csfs";
 int Preview(int source)
 {
  var control=Create("CreateSourceControl");
  try{
   if(source<0)return (int)Call(control,"StopPreviewSource");
   var type=Enum.ToObject(tvs.GetType("Tizen.TV.Broadcast.TVService.Types.Source",true),source);
   return (int)Call(control,"SetPreviewSource",type,PreviewOwner);
  }finally{(control as IDisposable)?.Dispose();}
 }
 void Run(string what,Action a){queue=queue.ContinueWith(_=>{try{a();}catch(Exception e){Log(what+" "+Err(e));}});}

 // The frame: parent gets the video view at x, y, w×h. Main thread.
 public bool AddCanvas(View parent,int x,int y,int w,int h,float radius)
 {
  RemoveCanvas();if(!Load())return false;
  try{
   var vcv=flux.GetType("Tizen.TV.FLUX.VideoCanvasView",true);
   canvas=(View)Activator.CreateInstance(vcv);canvas.Position2D=new Position2D(x,y);canvas.Size2D=new Size2D(w,h);
   try{vcv.GetProperty("CornerRadius").SetValue(canvas,new Vector4(radius,radius,radius,radius));}catch{}
   parent.Add(canvas);
   player=Activator.CreateInstance(Assembly.Load("Tizen.TV.Broadcast.TVWindowControl").GetType("Tizen.TV.Broadcast.TVWindowControl.TVWindowControlAPI",true));
   vcv.GetMethods().First(m=>m.Name=="SetPlayer"&&m.GetParameters().Length==1).Invoke(canvas,new[]{player});
   Hint("wm.hwc.window","1");Hint("wm.hwc.dynamic_opaque_window","0");
   Hint("wm.video.ignore.regular.aspect.ratio","1");Hint("wm.tvs.win.use.tvs","1");
   return true;
  }catch(Exception e){Log("canvas "+Err(e));RemoveCanvas();return false;}
 }
 // Window hints Samsung's Home sets for its video tiles: the compositor keeps the video plane under this window.
 void Hint(string key,string value)
 {
  try{if(hints.TryGetValue(key,out var id))Window.Default.SetAuxiliaryHintValue(id,value);else hints[key]=Window.Default.AddAuxiliaryHint(key,value);}
  catch(Exception e){Log("hint "+key+" "+Err(e));}
 }
 public void RemoveCanvas()
 {
  if(canvas==null)return;
  try{canvas.GetType().GetMethod("StopGeometryUpdate").Invoke(canvas,null);}catch{}
  try{canvas.Unparent();canvas.Dispose();}catch{}
  try{(player as IDisposable)?.Dispose();}catch{}
  canvas=null;player=null;
 }
 // The video: attached to this window while a frame is shown, given back to the TV viewer otherwise.
 public void Attach(int source)
 {
  if(!Load())return;
  if(attached){var v=canvas;Run("reframe",()=>{try{v?.GetType().GetMethod("StartGeometryUpdate").Invoke(v,null);}catch(Exception e){Log("geometry "+Err(e));}
   int mv=av!=null?(int)Call(av,"MuteVideo",0):-1;videoMuted=false;Log("reframe video="+mv);});return;}
  attached=true;
  int rid;try{rid=(int)Call(flux.GetType("Tizen.TV.FLUX.TVWindow",true),"GetResourceID",Window.Default);}catch(Exception e){Log("resource "+Err(e));attached=false;return;}
  var view=canvas;
  Run("attach",()=>{
   av??=Create("CreateAVControl");int s=(int)Call(av,"StartExclusiveAVSession");
   int pv=Preview(source);
   try{view?.GetType().GetMethod("StartGeometryUpdate").Invoke(view,null);}catch(Exception e){Log("geometry "+Err(e));}
   int r=SetXWindow((uint)rid);
   int mv=(int)Call(av,"MuteVideo",0),ma=(int)Call(av,"MuteAudio",0);
   Log("attach resource="+rid+" session="+s+" preview="+pv+" window="+r+" video="+mv+" audio="+ma);
  });
 }
 // Before the TV viewer takes the picture back: the preview must be fully torn down first, or its late teardown
 // leaves the full-screen picture black.
 public void Release(int ms)
 {
  Detach();
  try{queue.Wait(ms);}catch{}
 }
 // Off the Accueil with music playing: the picture goes, the sound and the session stay.
 public void SoundOnly()
 {
  if(!attached||av==null)return;
  Run("sound-only",()=>{int mv=(int)Call(av,"MuteVideo",1);videoMuted=true;Log("sound-only video="+mv);});
 }
 public void Detach()
 {
  if(!attached)return;attached=false;
  Hint("wm.video.ignore.regular.aspect.ratio","0");Hint("wm.tvs.win.use.tvs","0");Hint("wm.hwc.window","0");
  Run("detach",()=>{if(videoMuted&&av!=null){Call(av,"MuteVideo",0);videoMuted=false;}int r=SetXWindow(0);int p=Preview(-1);int s=av!=null?(int)Call(av,"EndExclusiveAVSession"):-1;Log("detach window="+r+" preview="+p+" session="+s);});
 }
}
