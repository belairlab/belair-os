using System;
using System.IO;
using System.Linq;
using System.Reflection;

// Live picture of an input inside a window, as Samsung's own Home does on its source tiles: the TV service previews
// the source and scales the main video into a rectangle, and a hole in the window (pixels written transparent,
// without blending) lets the video plane show through. Reached by reflection, so the build needs no Samsung
// assembly; any failure leaves the page as it was.
sealed class LiveTv
{
 public const string LogFile="/tmp/belair-live.txt";
 object src,video;Type sourceEnum;int screenW;
 public bool Shown,Previewing;
 public static void Log(string s){try{File.AppendAllText(LogFile,DateTime.Now.ToString("HH:mm:ss ")+s+"\n");}catch{}}
 static string Err(Exception x){while(x is TargetInvocationException&&x.InnerException!=null)x=x.InnerException;return x.GetType().Name+": "+x.Message;}

 bool Init()
 {
  if(video!=null)return true;
  try{
   var asm=Assembly.Load("Tizen.TV.Broadcast.TVService");
   var apiType=asm.GetType("Tizen.TV.Broadcast.TVService.TVServiceAPI",true);
   var api=apiType.GetMethod("Instance").Invoke(null,null);
   var main=Enum.ToObject(asm.GetType("Tizen.TV.Broadcast.TVService.Types.Profile",true),1);
   sourceEnum=asm.GetType("Tizen.TV.Broadcast.TVService.Types.Source",true);
   src=apiType.GetMethod("CreateSourceControl").Invoke(api,new object[]{main,(ushort)0});
   video=apiType.GetMethod("CreateVideoControl").Invoke(api,new object[]{main,(ushort)0});
   int[] d=GetSize();screenW=d!=null&&d[3]>0?d[3]:1920;
   Log("init ok default="+(d==null?"?":string.Join(",",d)));
   return true;
  }catch(Exception x){Log("init "+Err(x));video=null;return false;}
 }

 // Calls an interface method by name and argument count; ref arguments come back in args.
 static int Call(object target,string name,object[] args)
 {
  var m=target.GetType().GetInterfaces().SelectMany(i=>i.GetMethods()).Concat(target.GetType().GetMethods())
   .First(mi=>mi.Name==name&&mi.GetParameters().Length==args.Length);
  var r=m.Invoke(target,args);return r is int i?i:0;
 }

 int[] GetSize(){var a=new object[]{0,0,0,0};int r=Call(video,"GetSize",a);return r==0?new[]{(int)a[0],(int)a[1],(int)a[2],(int)a[3]}:null;}

 public int CurrentSource()
 {
  if(!Init())return -1;
  try{var a=new object[]{Enum.ToObject(sourceEnum,0)};int r=Call(src,"GetCurrentSourceInfo",a);return r==0?Convert.ToInt32(a[0]):-1000+r;}
  catch(Exception x){Log("source "+Err(x));return -1;}
 }

 // x, y, w, h in the 1920×1080 page; mode "size" scales the video already on screen, "preview" asks the TV service
 // to preview the input first (needed when another source or an app owns the main video).
 public bool Show(int source,int x,int y,int w,int h,string mode)
 {
  if(!Init())return false;
  try{
   int cur=CurrentSource();
   if(mode=="preview"&&!Previewing){int r=Call(src,"SetPreviewSource",new object[]{Enum.ToObject(sourceEnum,source),"com.samsung.tv.bixby-promotion"});Previewing=r==0;Log("preview "+source+" r="+r+" (current "+cur+")");}
   double k=screenW/1920.0;
   int s=Call(video,"SetSize",new object[]{(int)(x*k),(int)(y*k),(int)(h*k),(int)(w*k)});
   var now=GetSize();Shown=s==0;
   Log("size "+x+","+y+","+w+"x"+h+" k="+k+" r="+s+" now="+(now==null?"?":string.Join(",",now))+" current="+cur);
   return Shown;
  }catch(Exception e){Log("show "+Err(e));return false;}
 }

 public void Hide()
 {
  if(video==null||!Shown&&!Previewing)return;
  try{int r=Call(video,"SetDefaultSize",new object[0]);Log("default size r="+r);}catch(Exception x){Log("hide "+Err(x));}
  if(Previewing)try{int r=Call(src,"StopPreviewSource",new object[0]);Log("stop preview r="+r);}catch(Exception x){Log("stop "+Err(x));}
  Shown=Previewing=false;
 }
}
