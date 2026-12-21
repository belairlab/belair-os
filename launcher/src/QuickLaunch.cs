using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using System.Linq;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;
using Tizen.Applications;
// The vendor boot unit expects this application to accept its preload request.
// Acknowledge it and exit; interactive requests open the existing Quiet Home process.
public sealed partial class QuickLaunch : NUIApplication {
 sealed class WeatherDay { public string Date="",High="",Low="",Condition="",Rain=""; public int Code=-1; }
 sealed class WeatherHour { public string Time="",Temperature="--°",FeelsLike="--°",Precipitation="--%",Wind="--",Day=""; public int Code=-1; }
 sealed class WeatherSummary { public int Code=-1; public string Temperature="--°",Condition="Indisponible",High="",Low=""; public List<WeatherDay> Days=new List<WeatherDay>(); public List<WeatherHour> Hours=new List<WeatherHour>(); }
 sealed class MetroDeparture { public string Destination="",Time=""; public int Minutes; public bool Realtime,AtStop; }
 sealed class MetroSummary { public string Updated="",Source=""; public bool Available; public List<MetroDeparture> Next=new List<MetroDeparture>(); }
 sealed class TrafficSummary { public string Updated="",Header="",Description="",Effect=""; public bool Available,HasAlert; }
 sealed class NewsArticle { public string Title="",Summary="",Url="",Published="",Source="",Image=""; [System.Text.Json.Serialization.JsonIgnore] public long Sort; }
 sealed class MarketQuote { public string Symbol="",Name=""; public double Price,Previous,Open,DayHigh,DayLow,YearHigh,YearLow,Volume; public string Exchange="",Currency=""; public long Time,Start,End; public List<double> Points=new List<double>(); public List<long> Times=new List<long>(); }
 sealed class AssistModule { public View Strip,Ring,CloseBtn; public int Sel,First,Cw,Visible,MenuSel=-1; public bool Touched,OnClose,Opened,Recipes; public int Step=-1; public string Heard="",Answer=""; public string Kind="",Title="",Sub="",Extra=""; public double Progress=-1; public WeatherSummary Weather; public List<MarketQuote> Quotes; public List<FilmCard> Films; public List<TransitRow> Transit; public List<RowItem> Rows; public string Image=""; public RouteMap Map; }
 sealed class TransitRow { public string Line="",Color="",TextColor="",Destination=""; public List<int> Minutes=new List<int>(); }
 sealed class FilmCard { public string Title="",Year="",Genre="",Poster="",Where="",Kind="",Desc=""; public List<string> Ingredients,Steps; public List<string[]> Open=new List<string[]>(); }
 sealed class NewsSection { public string Name=""; public List<NewsArticle> Items=new List<NewsArticle>(); }
 sealed class NewsSummary { public string Updated=""; public List<NewsSection> Sections=new List<NewsSection>(); }
 [DllImport("libc.so.6")] static extern int malloc_trim(UIntPtr pad);
 // Give freed managed and native memory back to the system; the TV is short of RAM.
 static void TrimMemory(){try{GC.Collect(2,GCCollectionMode.Forced,true,true);GC.WaitForPendingFinalizers();GC.Collect();malloc_trim(UIntPtr.Zero);}catch{}}
 [DllImport("libcapi-appfw-app-control.so.0")] static extern int app_control_create(out IntPtr c);
 [DllImport("libcapi-appfw-app-control.so.0")] static extern int app_control_set_app_id(IntPtr c,string id);
 [DllImport("libcapi-appfw-app-control.so.0")] static extern int app_control_set_operation(IntPtr c,string op);
 [DllImport("libcapi-appfw-app-control.so.0")] static extern int app_control_add_extra_data(IntPtr c,string key,string val);
 [DllImport("libcapi-appfw-app-control.so.0")] static extern int app_control_send_launch_request(IntPtr c,IntPtr cb,IntPtr data);
 [DllImport("libcapi-appfw-app-control.so.0")] static extern int app_control_destroy(IntPtr c);
 [DllImport("libnotification.so.0")] static extern int notification_status_message_post(string m);
 [DllImport("libnotification.so.0")] static extern IntPtr notification_create(int type);
 [DllImport("libnotification.so.0")] static extern int notification_set_text(IntPtr n,int type,string text,string key,int argsType);
 [DllImport("libnotification.so.0")] static extern int notification_set_display_applist(IntPtr n,int list);
 [DllImport("libnotification.so.0")] static extern int notification_post(IntPtr n);
 [DllImport("libnotification.so.0")] static extern int notification_free(IntPtr n);
 // Banners: a small notification-level window over any input (Apple TV on HDMI included). It stays until OK or Back:
 // only those two keys are grabbed (topmost) while it is shown, every other key keeps going to the Apple TV.
 Window banner;readonly Queue<string[]> bannerQueue=new Queue<string[]>();bool bannerHeld;Tizen.NUI.Timer bannerTimer;
 // Return and Back from the TV remote; Mute also arrives from the Apple TV's remote (it drives the TV's sound).
 const int keyReturn=36,keyBack=166,keyMute=121;static volatile bool closeRequested,bannerVisible,panelShown;static DateTime ignoreAtvUntil=DateTime.MinValue;
 void ShowBanner(string title,string body,string colour="#669EFF"){
  ShowBanner(title,body,colour,"info");
 }
 void ShowBanner(string title,string body,string colour,string icon,string timeout="0"){
  bannerQueue.Enqueue(new[]{title,body,colour,icon,timeout});
  if(banner==null)NextBanner();
 }
 void NextBanner(){
  if(bannerQueue.Count==0)return;
  var b=bannerQueue.Dequeue();
  try{
   int w=820,h=176;string pic=b.Length>3?BannerPicture(b[3]):"";bool photo=pic!=""&&!pic.EndsWith(".svg");
   banner=new Window("BelAirBanner",new Rectangle(1920-w-48,48,w,h),true);
   banner.Type=WindowType.Notification;
   banner.SetNotificationLevel(NotificationLevel.High);
   banner.SetAcceptFocus(false);
   banner.BackgroundColor=new Color(0,0,0,0);
   var panel=new View{Size2D=new Size2D(w,h),BackgroundColor=new Color(.08f,.10f,.16f,.95f),CornerRadius=new Vector4(28,28,28,28),BorderlineWidth=2,BorderlineColor=new Color(1,1,1,.12f)};
   int pw=photo?172:112,tx=24+pw+22;
   var tile=new View{Position2D=new Position2D(24,(h-112)/2),Size2D=new Size2D(pw,112),CornerRadius=new Vector4(22,22,22,22),BackgroundColor=photo?new Color(0,0,0,.3f):new Color(b[2])};panel.Add(tile);
   if(pic!="")tile.Add(new ImageView{ResourceUrl=pic,Position2D=new Position2D(photo?0:18,photo?0:18),Size2D=new Size2D(photo?pw:76,photo?112:76),FittingMode=photo?FittingModeType.ScaleToFill:FittingModeType.ShrinkToFit,CornerRadius=photo?new Vector4(22,22,22,22):new Vector4(0,0,0,0)});
   panel.Add(new TextLabel{Text=b[0],Position2D=new Position2D(tx,16),Size2D=new Size2D(w-tx-28,48),PixelSize=30,TextColor=Color.White,VerticalAlignment=VerticalAlignment.Center});
   panel.Add(new TextLabel{Text=b[1],Position2D=new Position2D(tx,64),Size2D=new Size2D(w-tx-28,70),PixelSize=23,TextColor=new Color(1,1,1,.80f),MultiLine=true,VerticalAlignment=VerticalAlignment.Top});
   var hint=new TextLabel{Text=b.Length>4&&b[4]!="0"&&b[4]!=""?"":"OK ou clic central Apple TV pour fermer",Position2D=new Position2D(tx,h-40),Size2D=new Size2D(w-tx-28,28),PixelSize=18,TextColor=new Color(1,1,1,.5f),HorizontalAlignment=HorizontalAlignment.End};panel.Add(hint);
   banner.Add(panel);
   banner.KeyEvent+=(o,e)=>{if(e.Key.State!=Key.StateType.Down)return;string k=e.Key.KeyPressedName;Tlog("banner key "+k);if(k=="Return"||k=="KP_Enter"||k=="XF86Back"||k=="Back"||k=="Escape"||k=="XF86AudioMute")CloseBanner();};
   bool g1=banner.GrabKeyTopmost(keyReturn),g2=banner.GrabKeyTopmost(keyBack),g3=banner.GrabKeyTopmost(keyMute);
   banner.Show();bannerVisible=true;
   double secs;if(b.Length>4&&double.TryParse(b[4],NumberStyles.Float,CultureInfo.InvariantCulture,out secs)&&secs>=1){bannerTimer=new Tizen.NUI.Timer((uint)(Math.Min(secs,3600)*1000));bannerTimer.Tick+=(o,e)=>{CloseBanner();return false;};bannerTimer.Start();}
   if(!bannerHeld){bannerHeld=true;System.Threading.Interlocked.Increment(ref haBusy);}KeepWarm();
   Tlog("banner shown grab="+g1+","+g2+","+g3+" "+b[0]);
  }catch(Exception x){Tlog("banner fail "+x.GetType().Name+" "+x.Message);banner=null;}
 }
 void CloseBanner(){
  bannerTimer?.Stop();bannerTimer=null;
  try{if(banner!=null){banner.UngrabKeyTopmost(keyReturn);banner.UngrabKeyTopmost(keyBack);banner.UngrabKeyTopmost(keyMute);banner.Hide();banner.Dispose();banner=null;}}catch{banner=null;}
  bannerVisible=false;Tlog("banner closed");
  if(bannerQueue.Count>0){NextBanner();return;}
  if(bannerHeld){bannerHeld=false;haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}
 }
// Discreet alerts: a small card top right that closes by itself after a few seconds. It grabs no key and never takes
 // focus, so the film keeps playing and the remote keeps driving the Apple TV. Waits while a banner or the panel is up.
 Window toast;readonly Queue<string[]> toastQueue=new Queue<string[]>();Tizen.NUI.Timer toastTimer;Animation toastFade;
 static readonly System.Collections.Concurrent.ConcurrentQueue<string[]> pendingNotices=new System.Collections.Concurrent.ConcurrentQueue<string[]>();
 static void Notice(string title,string body,string icon,int seconds=8){pendingNotices.Enqueue(new[]{title,body,icon,seconds.ToString(CultureInfo.InvariantCulture),DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)});Tlog("notice "+title);}
 void NextToast(){
  if(toast!=null||banner!=null||panelShown||assistWin!=null||toastQueue.Count==0)return;
  while(toastQueue.Count>0){
   var c=toastQueue.Peek();long tk;
   bool stale=c.Length>4&&long.TryParse(c[4],out tk)&&(DateTime.UtcNow-new DateTime(tk,DateTimeKind.Utc)).TotalMinutes>20;
   bool newer=(c[2]=="pluie"||c[2]=="metro"||c[2]=="bourse")&&toastQueue.Skip(1).Any(x=>x[2]==c[2]);
   if(!stale&&!newer)break;
   toastQueue.Dequeue();Tlog("notice dropped ("+(stale?"old":"newer one queued")+") "+c[0]);}
  if(toastQueue.Count==0)return;
  var t=toastQueue.Dequeue();
  try{
   const int w=600,h=104;
   toast=new Window("BelAirToast",new Rectangle(1920-w-40,40,w,h),true);
   toast.Type=WindowType.Notification;toast.SetNotificationLevel(NotificationLevel.High);toast.SetAcceptFocus(false);toast.BackgroundColor=new Color(0,0,0,0);
   var card=new View{Size2D=new Size2D(w,h),BackgroundColor=new Color(.07f,.09f,.14f,.90f),CornerRadius=new Vector4(26,26,26,26),BorderlineWidth=1.5f,BorderlineColor=new Color(1,1,1,.14f),Opacity=0};
   var tile=new View{Position2D=new Position2D(20,20),Size2D=new Size2D(64,64),CornerRadius=new Vector4(18,18,18,18),BackgroundColor=new Color(Tint(t[2]))};card.Add(tile);
   string pic=BannerPicture(t[2]);if(pic!="")tile.Add(new ImageView{ResourceUrl=pic,Position2D=new Position2D(12,12),Size2D=new Size2D(40,40),FittingMode=FittingModeType.ShrinkToFit});
   card.Add(new TextLabel{Text=t[0],Position2D=new Position2D(104,16),Size2D=new Size2D(w-128,38),PixelSize=25,TextColor=Color.White,VerticalAlignment=VerticalAlignment.Center,Ellipsis=true});
   card.Add(new TextLabel{Text=t[1],Position2D=new Position2D(104,54),Size2D=new Size2D(w-128,32),PixelSize=19,TextColor=new Color(1,1,1,.75f),VerticalAlignment=VerticalAlignment.Center,Ellipsis=true});
   toast.Add(card);toast.Show();
   toastFade=new Animation(260);toastFade.AnimateTo(card,"Opacity",1f);toastFade.Play();
   int secs=int.TryParse(t[3],out var sv)?Math.Max(3,Math.Min(60,sv)):8;
   toastTimer=new Tizen.NUI.Timer((uint)secs*1000);toastTimer.Tick+=(o,e)=>{CloseToast(card);return false;};toastTimer.Start();
   if(!bannerHeld&&!watchHeld)KeepWarm();
   Tlog("notice shown "+t[0]);
  }catch(Exception x){Tlog("notice fail "+x.GetType().Name+" "+x.Message);toast=null;}
 }
 void CloseToast(View card){
  toastTimer?.Stop();toastTimer=null;
  void Done(){try{toast?.Hide();toast?.Dispose();}catch{}toast=null;toastFade=null;NextToast();}
  try{toastFade=new Animation(260);toastFade.AnimateTo(card,"Opacity",0f);toastFade.Finished+=(o,e)=>Done();toastFade.Play();}catch{Done();}
 }
// ---- voice assistant: the mic button (remap action "assist") → the TV's built-in microphone → Home Assistant ----
 // Speech-to-text and the agent are Groq services set up in Home Assistant. While listening the Apple TV is paused
 // (the TV's microphone also hears the film), and it plays again afterwards unless the request was to stop it.
 // The Mac runs Whisper and Qwen locally; when it sleeps, Groq takes over.
 const string assistStt="stt.groq_voix_reconnaissance_vocale",assistAgent="conversation.groq_assistant_assist",
  macStt="stt.mlx_whisper",macAgent="conversation.qwen_mac";
 static string assistSttBy="";
 Window assistWin;TextLabel assistTop,assistMain,assistSrc;View assistTile;Tizen.NUI.Timer assistTimer,assistClose;Animation assistPulse;
 static volatile int assistStage; // 0 idle, 1 listening, 2 thinking
 static volatile bool assistStop;static string assistConv="",assistBy="",assistConvBy="";static DateTime assistConvAt=DateTime.MinValue;
 static readonly System.Collections.Concurrent.ConcurrentQueue<string[]> assistUi=new System.Collections.Concurrent.ConcurrentQueue<string[]>();
 // A question typed instead of spoken (Home Assistant event "belair_ask" {text}): same tools, agents and card.
 static readonly System.Collections.Concurrent.ConcurrentQueue<string> pendingRemap=new System.Collections.Concurrent.ConcurrentQueue<string>();
 static readonly System.Collections.Concurrent.ConcurrentQueue<string> pendingAsk=new System.Collections.Concurrent.ConcurrentQueue<string>();
 static string assistTyped;
 void AskText(string t){
  if(assistStage!=0)return;
  assistStop=false;assistStage=2;assistBy="";assistSttBy="typed";assistTyped=t;assistWeb=false;
  ShowAssist("« "+t+" »","…",2);
  if(assistTimer==null){assistTimer=new Tizen.NUI.Timer(100);assistTimer.Tick+=(o,e)=>{
    while(assistUi.TryDequeue(out var u)){if(u.Length>3&&u[3]!=assistGen.ToString())continue;ShowAssist(u[0],u[1],int.Parse(u[2]));}
    if(assistWin==null&&assistStage==0){assistTimer=null;return false;}return true;};assistTimer.Start();}
  Task.Run(AssistRun);
 }
 // Double press: close the card and drop whatever is still being answered.
 void CancelAssist(){
  assistGen++;assistStop=true;Tlog("assist cancelled by double press");
  while(assistUi.TryDequeue(out _)){}
  CloseAssist();assistStage=0;assistTyped=null;
 }
 static volatile int assistGen;
 void Assist(){
  if(assistStage==1){assistStop=true;Tlog("assist stop by key");return;} // second press: that's all
  if(assistStage==2)return;
  assistStop=false;assistStage=1;assistBy="";assistSttBy="";assistWeb=false;
  ShowAssist("Assistant","Je t’écoute…",1);
  if(assistTimer==null){assistTimer=new Tizen.NUI.Timer(100);assistTimer.Tick+=(o,e)=>{
    while(assistUi.TryDequeue(out var u)){if(u.Length>3&&u[3]!=assistGen.ToString())continue;ShowAssist(u[0],u[1],int.Parse(u[2]));}
    if(assistWin==null&&assistStage==0){assistTimer=null;return false;}return true;};assistTimer.Start();}
  KeepWarm();Task.Run(AssistRun);
 }
 // stage 1 listening (red, pulsing), 2 thinking (amber), 3 answer (stays a while, then closes)
 void ShowAssist(string top,string main,int stage){
  try{
   var mod=stage==3?assistModule:null;
   int w=mod!=null&&mod.Recipes?1040:mod!=null&&mod.Kind!="text"||main.Length>150?820:640;
   int textW=w-140;float px=main.Length>420?22:25;int textH=MeasureText(main,textW,px);
   if(mod!=null&&mod.Kind=="text")mod=null;
   int modH=mod==null||mod.Kind=="text"?0:ModuleHeight(mod)+12,h=50+textH+modH+40;
   if(assistWin!=null&&(assistW!=w||assistH!=h)){ReleaseScreenKeys();try{assistWin.Hide();assistWin.Dispose();}catch{}assistWin=null;assistPulse?.Stop();assistPulse=null;}
   if(assistWin==null){
    assistW=w;assistH=h;
    HideMini();
    // a new film card replaces the old thumbnail's list
    if(mod!=null&&mod.Kind=="screen"&&mod!=miniMod){miniMod=null;miniExpire?.Stop();miniExpire=null;}
    assistWin=new Window("BelAirAssist",new Rectangle(1920-w-40,40,w,h),true);
    assistWin.Type=WindowType.Notification;assistWin.SetNotificationLevel(NotificationLevel.High);assistWin.SetAcceptFocus(false);assistWin.BackgroundColor=new Color(0,0,0,0);
    var card=new View{Size2D=new Size2D(w,h),BackgroundColor=new Color(.07f,.09f,.14f,.94f),CornerRadius=new Vector4(28,28,28,28),BorderlineWidth=1.5f,BorderlineColor=new Color(1,1,1,.14f)};
    int ty=mod==null?(h-72)/2:24;
    assistTile=new View{Position2D=new Position2D(24,ty),Size2D=new Size2D(72,72),CornerRadius=new Vector4(36,36,36,36),PivotPoint=new Position(.5f,.5f,.5f)};card.Add(assistTile);
    string pic=BannerPicture("micro");if(pic!="")assistTile.Add(new ImageView{ResourceUrl=pic,Position2D=new Position2D(16,16),Size2D=new Size2D(40,40),FittingMode=FittingModeType.ShrinkToFit});
    assistTop=new TextLabel{Position2D=new Position2D(116,18),Size2D=new Size2D(w-140,30),PixelSize=19,TextColor=new Color(1,1,1,.62f),VerticalAlignment=VerticalAlignment.Center,Ellipsis=true};card.Add(assistTop);
    assistMain=new TextLabel{Position2D=new Position2D(116,50),Size2D=new Size2D(w-140,textH),PixelSize=px,TextColor=Color.White,MultiLine=true,LineWrapMode=LineWrapMode.Word,VerticalAlignment=VerticalAlignment.Top,Ellipsis=true};card.Add(assistMain);
    if(mod!=null&&mod.Kind!="text")try{var box=new View{Position2D=new Position2D(24,50+textH+6),Size2D=new Size2D(w-48,modH-12)};BuildModule(box,mod,w-48);card.Add(box);if(mod.Kind=="screen"&&mod.Strip!=null){mod.Heard=top;mod.Answer=main;StartScreenPick(mod,box,card,w);}}catch(Exception x){Tlog("assist module "+x.GetType().Name+" "+x.Message);}
    // which services did the work: speech-to-text, then the agent that answered
    assistSrc=new TextLabel{Position2D=new Position2D(116,h-36),Size2D=new Size2D(w-140,24),PixelSize=16,TextColor=new Color(1,1,1,.45f),VerticalAlignment=VerticalAlignment.Center,Ellipsis=true};card.Add(assistSrc);
    assistWin.Add(card);assistWin.Show();
   }
   assistTop.Text=top;assistMain.Text=main;assistMain.PixelSize=px;
   if(screenGrab&&stage==3){assistSrc.Text=ScreenHint(screenMod);}else
   assistSrc.Text=stage==1?(assistMic=="tv"?"Micro de la TV":""):stage==2?"Voix : "+SttLabel():"Voix : "+SttLabel()+(assistBy!=""?" · Réponse : "+AgentLabel(assistBy):"");
   assistTile.BackgroundColor=new Color(stage==1?"#E5484D":stage==2?"#E5A00D":"#7C5CFF");
   assistPulse?.Stop();assistPulse=null;assistTile.Scale=new Vector3(1,1,1);
   if(stage==1){assistPulse=new Animation(900){Looping=true};var k=new KeyFrames();k.Add(0,new Vector3(1,1,1));k.Add(.5f,new Vector3(1.12f,1.12f,1));k.Add(1,new Vector3(1,1,1));assistPulse.AnimateBetween(assistTile,"Scale",k);assistPulse.Play();}
   assistClose?.Stop();assistClose=null;
   if(stage==3){uint ms=(uint)(screenGrab?(screenMod!=null&&screenMod.Recipes?300000:60000):mod!=null&&mod.Kind!="text"?25000:Math.Min(30000,8000+main.Length*60));assistClose=new Tizen.NUI.Timer(ms);assistClose.Tick+=(o,e)=>{if(screenGrab&&screenMod!=null)MinimizeScreen();else CloseAssist();return false;};assistClose.Start();}
  }catch(Exception x){Tlog("assist ui "+x.GetType().Name+" "+x.Message);}
 }
 int assistW,assistH;
 // Height of the answer once wrapped at this width (2 lines at least, 16 at most; longer ones end with "…").
 static int MeasureText(string t,int width,float px){
  int line=(int)Math.Ceiling(px*1.36f),h=0;
  try{var probe=new TextLabel{Text=t,PixelSize=px,MultiLine=true,LineWrapMode=LineWrapMode.Word};h=(int)Math.Ceiling(probe.GetHeightForWidth(width));probe.Dispose();}catch{}
  if(h<=0)h=(int)Math.Ceiling(t.Length*px*.52f/width+1)*line;
  return Math.Max(2*line,Math.Min(16*line,h+6));
 }
 static int ModuleHeight(AssistModule m){
  switch(m.Kind){
   case "playing":return 104;
   case "weather":return 300;
   case "markets":return m.Quotes.Count*60;
   case "films":return 318;
   case "transit":return m.Transit.Count*56;
   default:return Math.Max(0,ModuleHeightMore(m));
  }
 }
 static TextLabel Lbl(string t,int x,int y,int w,int h,float px,Color c,HorizontalAlignment ha=HorizontalAlignment.Begin){
  return new TextLabel{Text=t,Position2D=new Position2D(x,y),Size2D=new Size2D(w,h),PixelSize=px,TextColor=c,HorizontalAlignment=ha,VerticalAlignment=VerticalAlignment.Center,Ellipsis=true};
 }
 static string WeatherIcon(int code){return code<=1?"soleil":code<=3||code==45||code==48?"nuage":code>=71&&code<=77||code==85||code==86?"neige":code<0?"nuage":"pluie";}
 static ImageView Pic(string name,int x,int y,int size){string f=BannerPicture(name);return new ImageView{ResourceUrl=f,Position2D=new Position2D(x,y),Size2D=new Size2D(size,size),FittingMode=FittingModeType.ShrinkToFit};}
 static void BuildModule(View box,AssistModule m,int w){
  if(BuildModuleMore(box,m,w))return;
  var dim=new Color(1,1,1,.6f);var faint=new Color(1,1,1,.08f);
  if(m.Kind=="playing"){
   box.Add(Lbl(m.Title,0,0,w,40,28,Color.White));box.Add(Lbl(m.Sub,0,40,w,28,19,dim));
   if(m.Progress>=0){box.Add(new View{Position2D=new Position2D(0,82),Size2D=new Size2D(w-150,6),BackgroundColor=new Color(1,1,1,.18f),CornerRadius=new Vector4(3,3,3,3)});
    box.Add(new View{Position2D=new Position2D(0,82),Size2D=new Size2D(Math.Max(6,(int)((w-150)*m.Progress)),6),BackgroundColor=new Color("#7C5CFF"),CornerRadius=new Vector4(3,3,3,3)});
    box.Add(Lbl(m.Extra,w-138,70,138,30,17,dim,HorizontalAlignment.End));}
   return;
  }
  if(m.Kind=="weather"){
   var wx=m.Weather;
   int focus=m.Extra.StartsWith("day:")?int.Parse(m.Extra.Substring(4)):-1;
   int from=-1,to=-1;if(m.Extra.StartsWith("span:")){var pr=m.Extra.Substring(5).Split('-');from=int.Parse(pr[0]);to=int.Parse(pr[1]);}
   DateTime d0=wx.Days.Count>0&&DateTime.TryParse(wx.Days[0].Date,out var dd0)?dd0:DateTime.Today;
   Func<int,string> dname=i=>{string n=i==0?"aujourd’hui":i==1?"demain":d0.AddDays(i).ToString("dddd",fr);return char.ToUpper(n[0])+n.Substring(1);};
   string place=m.Title!=""?m.Title+" · ":"";
   if(focus>0&&focus<wx.Days.Count){var fd=wx.Days[focus];
    box.Add(Pic(WeatherIcon(fd.Code),0,4,72));box.Add(Lbl(fd.High,88,0,150,80,58,Color.White));
    box.Add(Lbl(place+dname(focus)+" · "+fd.Condition,240,8,w-240,34,24,Color.White));box.Add(Lbl("Max "+fd.High+" · Min "+fd.Low+(fd.Rain!=""?" · Pluie "+fd.Rain.Replace("%"," %"):""),240,42,w-240,30,19,dim));}
   else{
    box.Add(Pic(WeatherIcon(wx.Code),0,4,72));box.Add(Lbl(wx.Temperature,88,0,150,80,58,Color.White));
    box.Add(Lbl(place+(from>=0?char.ToUpper(m.Sub[0])+m.Sub.Substring(1)+" · ":"")+wx.Condition,240,8,w-240,34,24,Color.White));box.Add(Lbl(wx.Days.Count>0?"Max "+wx.Days[0].High+" · Min "+wx.Days[0].Low:"",240,42,w-240,30,19,dim));}
   box.Add(new View{Position2D=new Position2D(0,92),Size2D=new Size2D(w,96),BackgroundColor=faint,CornerRadius=new Vector4(16,16,16,16)});
   if(from>=0){
    // several days: one column per day, with the rain chance
    var idx=Enumerable.Range(from,to-from+1).Take(7).ToList();int cw=w/Math.Max(1,idx.Count);
    for(int k=0;k<idx.Count;k++){var dd=wx.Days[idx[k]];int x=k*cw;
     box.Add(Lbl(dname(idx[k]),x,96,cw,24,17,dim,HorizontalAlignment.Center));box.Add(Pic(WeatherIcon(dd.Code),x+cw/2-14,122,28));
     box.Add(Lbl(dd.High+" / "+dd.Low,x,152,cw,28,18,Color.White,HorizontalAlignment.Center));
     box.Add(Lbl(dd.Condition,x,200,cw,26,15,dim,HorizontalAlignment.Center));
     box.Add(Lbl(dd.Rain!=""?"Pluie "+dd.Rain.Replace("%"," %"):"",x,234,cw,28,18,Color.White,HorizontalAlignment.Center));}
    return;
   }
   // the hours of the day asked (8h to 23h for a later day), then the following days
   var hours=focus>0?wx.Hours.Where(h=>h.Day==d0.AddDays(focus).ToString("yyyy-MM-dd")&&new[]{"08","11","14","17","20","23"}.Any(t=>h.Time.StartsWith(t))).Take(6).ToList():wx.Hours.Take(6).ToList();
   int hw=w/6;
   for(int i=0;i<hours.Count;i++){var hr=hours[i];int x=i*hw;
    box.Add(Lbl(hr.Time.Replace(":00","h"),x,96,hw,24,17,dim,HorizontalAlignment.Center));box.Add(Pic(WeatherIcon(hr.Code),x+hw/2-14,122,28));
    box.Add(Lbl(hr.Temperature+(hr.Precipitation!="--%"&&hr.Precipitation!="0%"?"  "+hr.Precipitation:""),x,152,hw,28,18,Color.White,HorizontalAlignment.Center));}
   int start=Math.Max(1,focus+1);
   var days=wx.Days.Skip(start).Take(4).ToList();int dw=w/Math.Max(1,days.Count);
   for(int i=0;i<days.Count;i++){var dd=days[i];int x=i*dw;
    box.Add(Lbl(dname(start+i),x,200,dw,26,18,dim,HorizontalAlignment.Center));box.Add(Pic(WeatherIcon(dd.Code),x+dw/2-16,228,32));
    box.Add(Lbl(dd.High+" / "+dd.Low,x,262,dw,28,19,Color.White,HorizontalAlignment.Center));}
   return;
  }
  if(m.Kind=="markets"){
   for(int i=0;i<m.Quotes.Count;i++){var q=m.Quotes[i];int y=i*60;double pct=BPct(q);var col=new Color(pct>=0?"#2FBF71":"#E5484D");
    box.Add(new View{Position2D=new Position2D(0,y),Size2D=new Size2D(w,52),BackgroundColor=faint,CornerRadius=new Vector4(14,14,14,14)});
    box.Add(Lbl(q.Name,16,y,250,52,21,Color.White));box.Add(Lbl(Price(q),270,y,190,52,21,Color.White,HorizontalAlignment.End));
    box.Add(new View{Position2D=new Position2D(476,y+11),Size2D=new Size2D(104,30),BackgroundColor=col,CornerRadius=new Vector4(15,15,15,15)});
    box.Add(Lbl((pct>=0?"+":"")+pct.ToString("0.00",fr)+" %",476,y+11,104,30,17,Color.White,HorizontalAlignment.Center));
    if(q.Points.Count>2){double lo=q.Points.Min(),hi=q.Points.Max();if(q.Previous>0){lo=Math.Min(lo,q.Previous);hi=Math.Max(hi,q.Previous);}double span=Math.Max(1e-9,hi-lo);
     int n=Math.Min(36,q.Points.Count),sx=600,sw=w-sx-12;float bw=(float)sw/n;
     for(int k=0;k<n;k++){double v=q.Points[(int)((long)k*(q.Points.Count-1)/Math.Max(1,n-1))];int bh=Math.Max(2,(int)((v-lo)/span*34));
      box.Add(new View{Position2D=new Position2D(sx+(int)(k*bw),y+44-bh),Size2D=new Size2D(Math.Max(2,(int)bw-1),bh),BackgroundColor=new Color(col.R,col.G,col.B,.75f)});}}}
   return;
  }
  if(m.Kind=="films"){
   int n=m.Films.Count,cw=w/3,pw=180,ph=240;
   for(int i=0;i<n;i++){var f=m.Films[i];int x=i*cw+(cw-pw)/2;
    box.Add(PosterView(f,x,0,pw,ph));
    box.Add(Lbl(f.Title,i*cw+6,ph+6,cw-12,30,20,Color.White,HorizontalAlignment.Center));
    box.Add(Lbl(string.Join(" · ",new[]{f.Year,f.Genre}.Where(t=>t!="")),i*cw+6,ph+38,cw-12,26,16,dim,HorizontalAlignment.Center));}
   return;
  }
  if(m.Kind=="transit"){
   for(int i=0;i<m.Transit.Count;i++){var t=m.Transit[i];int y=i*56;
    box.Add(new View{Position2D=new Position2D(0,y),Size2D=new Size2D(w,48),BackgroundColor=faint,CornerRadius=new Vector4(14,14,14,14)});
    string shortLine=t.Line.Split(' ').Last();Color bg,fg;try{bg=new Color("#"+(t.Color!=""?t.Color:"7C5CFF"));fg=new Color("#"+(t.TextColor!=""?t.TextColor:"FFFFFF"));}catch{bg=new Color("#7C5CFF");fg=Color.White;}
    box.Add(new View{Position2D=new Position2D(10,y+6),Size2D=new Size2D(60,36),BackgroundColor=bg,CornerRadius=new Vector4(18,18,18,18)});
    box.Add(Lbl(shortLine,10,y+6,60,36,20,fg,HorizontalAlignment.Center));
    box.Add(Lbl(t.Line.Contains(" ")?t.Line.Substring(0,t.Line.LastIndexOf(' ')):"",82,y,90,48,15,dim));
    box.Add(Lbl(t.Destination,172,y,w-172-230,48,21,Color.White));
    box.Add(Lbl(string.Join(" · ",t.Minutes.Select(x=>x==0?"à quai":x+" min")),w-230,y,218,48,21,Color.White,HorizontalAlignment.End));}
   return;
  }
 }

 // ---- picking a film or series on the card: ◀ ▶ moves, OK opens a menu of the apps that have it, OK again opens it ----
 static readonly string[] screenKeys={"Left","Right","Up","Down","Return","KP_Enter","XF86Back","XF86Exit"};
 bool screenGrab;AssistModule screenMod;View screenBox,screenMenu;
 void StartScreenPick(AssistModule m,View box,View card,int w){
  screenMod=m;screenBox=box;screenMenu=null;m.MenuSel=-1;m.OnClose=false;
  // « Fermer », top right of the card: ▲ to reach it
  if(assistTop!=null)assistTop.Size2D=new Size2D(w-140-150,30);
  var cb=new View{Position2D=new Position2D(w-160,14),Size2D=new Size2D(136,38),BackgroundColor=new Color(1,1,1,.10f),CornerRadius=new Vector4(12,12,12,12)};
  cb.Add(Lbl("✕  Fermer",0,0,136,38,17,Color.White,HorizontalAlignment.Center));card.Add(cb);m.CloseBtn=cb;
  IntPtr h=NativeWindow(assistWin);int n=0;
  if(h!=IntPtr.Zero)foreach(var k in screenKeys)if(ecore_wl2_window_keygrab_set(h,k,0,0,0,grabOverride)||ecore_wl2_window_keygrab_set(h,k,0,0,0,grabExclusive))n++;
  if(n==0){Tlog("screen pick no keys");return;}
  assistWin.KeyEvent+=OnScreenKey;screenGrab=true;Tlog("screen pick keys="+n+" titles="+m.Films.Count);
  if(m.Recipes&&m.Step>=0){m.MenuSel=m.Step;DrawRecipe();}
 }
 bool closingAll;
 void ReleaseScreenKeys(){
  if(!screenGrab)return;screenGrab=false;
  if(screenMod!=null&&screenMod.Recipes)screenMod.Step=screenMod.MenuSel;
  if(screenMod!=null&&!closingAll)miniMod=screenMod;
  try{IntPtr h=NativeWindow(assistWin);if(h!=IntPtr.Zero)foreach(var k in screenKeys)ecore_wl2_window_keygrab_unset(h,k,0,0);assistWin.KeyEvent-=OnScreenKey;}catch{}
  screenMod=null;screenBox=null;screenMenu=null;
 }
 void OnScreenKey(object o,Window.KeyEventArgs e){
  if(e.Key==null||e.Key.State!=Key.StateType.Down||screenMod==null)return;
  string k=e.Key.KeyPressedName;var m=screenMod;
  try{
   // stay open while being used
   m.Touched=true;
   assistClose?.Stop();assistClose=new Tizen.NUI.Timer(m.Recipes?300000u:60000u);assistClose.Tick+=(a,b)=>{MinimizeScreen();return false;};assistClose.Start();
   bool ok=k=="Return"||k=="KP_Enter",back=k=="XF86Back"||k=="XF86Exit";
   if(m.Recipes&&RecipeKey(m,k,ok,back))return;
   if(m.MenuSel>=0){
    var f=m.Films[m.Sel];int count=Math.Max(1,f.Open.Count);
    if(back||k=="Left"){CloseScreenMenu();return;}
    if(k=="Up"||k=="Down"){m.MenuSel=(m.MenuSel+(k=="Up"?-1:1)+count)%count;DrawScreenMenu();return;}
    if(ok){
     if(f.Open.Count==0){CloseScreenMenu();return;}
     var opt=f.Open[m.MenuSel];Tlog("screen open "+f.Title+" -> "+opt[1]);
     pendingRemap.Enqueue(opt[1]);m.Opened=true;m.MenuSel=-1;MinimizeScreen();}
    return;
   }
   if(back){MinimizeScreen();return;}
   if(k=="Up"&&!m.OnClose){m.OnClose=true;PaintScreenFocus();return;}
   if(m.OnClose){if(k=="Down"){m.OnClose=false;PaintScreenFocus();}else if(ok)CloseScreenAll();return;}
   if(k=="Left"||k=="Right"){
    int s=Math.Max(0,Math.Min(m.Films.Count-1,m.Sel+(k=="Left"?-1:1)));if(s==m.Sel)return;m.Sel=s;
    if(m.Sel<m.First)m.First=m.Sel;if(m.Sel>=m.First+m.Visible)m.First=m.Sel-m.Visible+1;
    var an=new Animation(180);an.AnimateTo(m.Strip,"PositionX",(float)(-m.First*m.Cw));an.AnimateTo(m.Ring,"PositionX",(float)(m.Sel*m.Cw+m.Cw/2-m.Ring.Size2D.Width/2));an.Play();
    return;
   }
   if(ok){m.MenuSel=0;if(m.Recipes)DrawRecipe();else DrawScreenMenu();}
  }catch(Exception x){Tlog("screen key "+x.GetType().Name+" "+x.Message);}
 }

 void PaintScreenFocus(){
  var m=screenMod;if(m==null)return;
  if(m.CloseBtn!=null)m.CloseBtn.BackgroundColor=m.OnClose?new Color("#E5484D"):new Color(1,1,1,.10f);
  if(m.Ring!=null)m.Ring.Opacity=m.OnClose?0f:1f;
 }
 // ---- the film card, shrunk: a thumbnail top right that stays until « Fermer » (or a double press of the assistant key) ----
 static AssistModule miniMod;Window miniWin;Tizen.NUI.Timer miniExpire;
 void MinimizeScreen(){
  var m=screenMod;if(m==null){CloseAssist();return;}
  miniMod=m;Tlog("screen minimised "+(m.Opened?"after opening ":"")+m.Films[m.Sel].Title);
  CloseAssist();
 }
 void CloseScreenAll(){Tlog("screen closed");closingAll=true;miniMod=null;miniExpire?.Stop();miniExpire=null;HideMini();CloseAssist();closingAll=false;}
 void ReopenScreen(){
  var m=miniMod;if(m==null)return;
  HideMini();m.Touched=true;assistModule=m;assistBy=m.Recipes?"recettes":"films";
  ShowAssist(m.Heard,m.Answer,3);
 }
 void HideMini(){if(miniWin==null)return;try{miniWin.Hide();miniWin.Dispose();}catch{}miniWin=null;}
 void ShowMini(){
  try{
   HideMini();var m=miniMod;if(m==null||m.Films.Count==0)return;
   var f=m.Films[Math.Max(0,Math.Min(m.Films.Count-1,m.Sel))];
   int w=420,h=112;
   miniWin=new Window("BelAirMini",new Rectangle(1920-w-40,40,w,h),true);
   miniWin.Type=WindowType.Notification;miniWin.SetNotificationLevel(NotificationLevel.Medium);miniWin.SetAcceptFocus(false);miniWin.BackgroundColor=new Color(0,0,0,0);
   var card=new View{Size2D=new Size2D(w,h),BackgroundColor=new Color(.07f,.09f,.14f,.90f),CornerRadius=new Vector4(20,20,20,20),BorderlineWidth=1.5f,BorderlineColor=new Color(1,1,1,.14f)};
   card.Add(PosterView(f,12,12,59,88));
   card.Add(Lbl(m.Recipes?(m.Step>=0?"Recette · "+(m.Step==0?"ingrédients":"étape "+m.Step+" / "+(f.Steps?.Count??0)):"Recettes · "+m.Films.Count):m.Opened?"En cours":"Suggestions · "+m.Films.Count+" titres",86,12,w-100,22,15,new Color(1,1,1,.55f),HorizontalAlignment.Begin));
   card.Add(Lbl(f.Title,86,34,w-100,32,21,Color.White,HorizontalAlignment.Begin));
   card.Add(Lbl(m.Recipes&&m.Step>=0?"Touche IA : rouvrir la recette":"Touche IA : rouvrir la liste",86,72,w-100,24,14,new Color(1,1,1,.55f),HorizontalAlignment.Begin));
   miniWin.Add(card);miniWin.Show();
   // never left on for the night
   if(miniExpire==null){miniExpire=new Tizen.NUI.Timer(3*3600*1000);miniExpire.Tick+=(o,e)=>{miniExpire=null;if(miniMod!=null&&assistWin==null){miniMod=null;HideMini();}return false;};miniExpire.Start();}
  }catch(Exception x){Tlog("screen mini "+x.GetType().Name+" "+x.Message);}
 }
 void CloseScreenMenu(){if(screenMod!=null)screenMod.MenuSel=-1;if(screenMenu!=null){screenBox?.Remove(screenMenu);screenMenu.Dispose();screenMenu=null;}}
 void DrawScreenMenu(){
  var m=screenMod;if(m==null||screenBox==null)return;
  if(screenMenu!=null){screenBox.Remove(screenMenu);screenMenu.Dispose();}
  var f=m.Films[m.Sel];int w=screenBox.Size2D.Width,h=screenBox.Size2D.Height;
  screenMenu=new View{Size2D=new Size2D(w,h),BackgroundColor=new Color(.07f,.09f,.14f,.97f),CornerRadius=new Vector4(16,16,16,16)};
  int pw=Math.Min(160,(h-20)*2/3),ph=pw*3/2;
  screenMenu.Add(PosterView(f,10,(h-ph)/2,pw,ph));
  int x=pw+40,tw=w-x-10;
  screenMenu.Add(Lbl(f.Title+(f.Year!=""?" ("+f.Year+")":""),x,8,tw,34,24,Color.White,HorizontalAlignment.Begin));
  screenMenu.Add(Lbl(f.Genre+(f.Kind!=""?"  ·  "+f.Kind:""),x,42,tw,24,16,new Color("#F5C518"),HorizontalAlignment.Begin));
  if(f.Open.Count==0){
   screenMenu.Add(Lbl("Pas sur les applis de l’Apple TV"+(f.Where!=""?" ("+f.Where+")":"")+".",x,86,tw,60,19,new Color(1,1,1,.75f),HorizontalAlignment.Begin));
   var b=new View{Position2D=new Position2D(x,h-62),Size2D=new Size2D(220,48),BackgroundColor=new Color("#7C5CFF"),CornerRadius=new Vector4(12,12,12,12)};
   b.Add(Lbl("Retour",0,0,220,48,19,Color.White,HorizontalAlignment.Center));screenMenu.Add(b);
  }else{
   screenMenu.Add(Lbl("Ouvrir dans :",x,76,tw,26,17,new Color(1,1,1,.6f),HorizontalAlignment.Begin));
   int by=108,bh=Math.Min(48,(h-by-6)/Math.Min(4,f.Open.Count)-8);
   for(int i=0;i<f.Open.Count&&i<4;i++){bool sel=i==m.MenuSel;
    var b=new View{Position2D=new Position2D(x,by+i*(bh+8)),Size2D=new Size2D(Math.Min(tw,360),bh),BackgroundColor=sel?new Color("#7C5CFF"):new Color(1,1,1,.08f),CornerRadius=new Vector4(12,12,12,12)};
    b.Add(Lbl(f.Open[i][0],18,0,Math.Min(tw,360)-36,bh,19,Color.White,HorizontalAlignment.Begin));screenMenu.Add(b);}
  }
  screenBox.Add(screenMenu);
 }
 void CloseAssist(){
  assistClose?.Stop();assistClose=null;assistPulse?.Stop();assistPulse=null;
  ReleaseScreenKeys();
  try{assistWin?.Hide();assistWin?.Dispose();}catch{}
  assistWin=null;assistTop=null;assistMain=null;assistSrc=null;assistTile=null;assistW=0;assistH=0;
  if(miniMod!=null&&assistStage==0)ShowMini();
 }
 static void AssistRun(){
  bool paused=false;string heard="";string gen=assistGen.ToString();runGen=gen;string said=null;var runClock=Stopwatch.StartNew();
  try{
   string typed=assistTyped;assistTyped=null;
   if(typed!=null){heard=typed;macUp=MacAwake();goto answer;}
   // The remote's microphone is close to the voice: playback goes on. Only the TV's own microphone, which hears
   // the room and ducks the sound, needs the Apple TV paused while it records.
   var playing=Task.Run(()=>{try{string js=HaGet("/api/states/media_player.appletv_appletv");if(js!=null)using(var d=JsonDocument.Parse(js))return Str(d.RootElement,"state")=="playing";}catch{}return false;});
   beforeTvMic=()=>{if(playing.Wait(1500)&&playing.Result){paused=true;HaPost("/api/services/media_player/media_pause","{\"entity_id\":\"media_player.appletv_appletv\"}");}};
   Task.Run(WarmMac);
   bool spoke;byte[] pcm=RecordSpeech(out spoke);
   if(!spoke){said="(rien entendu)";assistUi.Enqueue(new[]{"Assistant","Je n’ai rien entendu.","3",gen});return;}
   assistStage=2;assistUi.Enqueue(new[]{"Assistant","Je réfléchis…","2",gen});
   macDown=false;heard=(Transcribe(pcm)??"").Trim();
   if(heard!=""&&Gibberish(heard)){Tlog("assist gibberish: "+heard);said="(transcription rejetée)";assistUi.Enqueue(new[]{"Assistant","Je n’ai pas bien compris, réessaie.","3",gen});return;}
   if(heard==""){said=macDown?"(Mac indisponible)":"(rien compris)";assistUi.Enqueue(new[]{"Assistant",macDown?"Le Mac est en veille ou ne répond pas : je ne peux pas transcrire.":"Je n’ai pas compris, réessaie.","3",gen});return;}
   assistUi.Enqueue(new[]{"« "+heard+" »","…","2",gen});
   answer:
   assistModule=null;assistHeardTop="« "+heard+" »";
   // letters spelled out ("Pantin, P-A-N-T-I-N", "A-U-R-A-Y") come back as one word
   heard=Regex.Replace(heard,@"\b(?:[A-Za-z]\s?-\s?){2,}[A-Za-z]\b",m=>m.Value.Replace("-","").Replace(" ",""));
   string answer=MemoryCommand(heard,out string rerun);
   if(rerun!=null){Tlog("assist rerun: "+rerun);heard=rerun;assistHeardTop="« "+heard+" »";assistUi.Enqueue(new[]{assistHeardTop,"…","2",gen});}
   answer=answer??NotesCommand(heard)??TimerCommand(heard)??MediaCommand(heard,ref paused)??VolumeCommand(heard)??SourceCommand(heard)??AppSearch(heard,ref paused)??AppCommand(heard,ref paused)??AssistTools(heard)??Converse(heard);
   said=answer;
   assistUi.Enqueue(new[]{"« "+heard+" »",answer!=""?answer:"L’assistant ne répond pas pour le moment.","3",gen});
   if(answer!=""&&assistBy!="mémoire")Remember(heard,answer);
  }catch(Exception x){Tlog("assist "+x.GetType().Name+" "+x.Message);said="(erreur "+x.GetType().Name+")";assistUi.Enqueue(new[]{"Assistant","L’assistant a rencontré une erreur.","3",gen});}
  finally{
   if(gen==assistGen.ToString())assistStage=0;
   if(said!=null)LogRequest(heard,assistBy==""?"aucun":assistBy,runClock.ElapsedMilliseconds,said);
   if(paused&&!Regex.IsMatch(heard,@"pause|stop|arr[eê]t|coupe|[ée]tein",RegexOptions.IgnoreCase))HaPost("/api/services/media_player/media_play","{\"entity_id\":\"media_player.appletv_appletv\"}");
  }
 }
 // Speech capture, 16 kHz 16-bit mono in 50 ms chunks: the remote's own microphone when it answers, else the TV's.
 // Speech starts when the level rises well above the quietest moment heard so far, and ends after 700 ms back down
 // (relative to the quiet level and to how loud the speech was), at 10 s, or on a second press of the mic button.
 // The Mac may have pushed Qwen out of memory while idle: a one-token chat during the speech pages it back in.
 // (Whisper stays wired in memory on the Mac; a silent clip made it hallucinate for seconds.)
 static void WarmMac(){
  var sw=Stopwatch.StartNew();
  try{
   if(!MacAwake())return;
   OllamaChat(new[]{new[]{"user","ok"}},false,1);
   Tlog("assist warm "+sw.ElapsedMilliseconds+"ms");
  }catch(Exception x){Tlog("assist warm "+x.GetType().Name);}
 }
 static byte[] RecordSpeech(out bool spoke){
  byte[] r=RecordRemote(out spoke);if(r!=null){assistMic="remote";return r;}
  if(assistStop){spoke=false;beforeTvMic=null;Tlog("assist cancelled before the TV mic");return null;}
  assistMic="tv";try{beforeTvMic?.Invoke();}catch{}beforeTvMic=null;return RecordBuiltin(out spoke);
 }
 static Action beforeTvMic;
 static string assistMic="";
 static byte[] RecordBuiltin(out bool spoke){
  // media.role voice-recognition: the TV's audio server ducks every other sound to 0 while this records
  var psi=new ProcessStartInfo("/usr/bin/parecord","--device=tizentv-builtin-source --rate=16000 --channels=1 --format=s16le --raw --property=media.role=voice-recognition"){RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false};
  using(var p=Process.Start(psi)){
   var st=p.StandardOutput.BaseStream;var buf=new byte[1600];
   byte[] res=Capture(()=>{int got=0;while(got<buf.Length){int k=st.Read(buf,got,buf.Length-got);if(k<=0)break;got+=k;}return got<=0?null:buf.AsSpan(0,got).ToArray();},"tv",out spoke);
   try{p.Kill();}catch{}
   return res;
  }
 }
 static byte[] Capture(Func<byte[]> next,string mic,out bool spoke){
  spoke=false;var ms=new MemoryStream();var sw=Stopwatch.StartNew();double floor=1e9,peak=0,speechPeak=0;int quiet=0,loud=0;long startAt=0;
  var trace=new System.Text.StringBuilder();
  while(!assistStop&&sw.ElapsedMilliseconds<10000){
   byte[] c=next();if(c==null)break;ms.Write(c,0,c.Length);
   double sum=0;for(int i=0;i+1<c.Length;i+=2){double v=(short)(c[i]|c[i+1]<<8);sum+=v*v;}double rms=Math.Sqrt(sum/Math.Max(1,c.Length/2));
   peak=Math.Max(peak,rms);floor=Math.Max(60,Math.Min(floor,rms));if(trace.Length<400)trace.Append((int)(rms/100)).Append(' ');
   if(!spoke){
    if(sw.ElapsedMilliseconds>250&&rms>Math.Max(400,floor*3)){if(++loud>=2){spoke=true;startAt=sw.ElapsedMilliseconds;quiet=0;speechPeak=rms;}}else loud=0;
    if(!spoke&&sw.ElapsedMilliseconds>5000)break;
   }else{
    speechPeak=Math.Max(speechPeak,rms);
    if(rms<Math.Max(floor*2.5,speechPeak*.12))quiet++;else quiet=0;
    if(quiet>=14&&sw.ElapsedMilliseconds-startAt>500)break;
   }
  }
  if(assistStop&&ms.Length>16000)spoke=true; // stopped by hand: send what was said
  Tlog("assist rec "+mic+" "+ms.Length/32+"ms floor="+(int)floor+" peak="+(int)peak+" speech="+(int)speechPeak+" spoke="+spoke+" trace="+trace);
  return ms.ToArray();
 }

 // The remote's microphone over Bluetooth, as YouTube's voice search uses it: the TV asks the remote to send its voice
 // and the audio arrives through a callback of the TV's Bluetooth library. The callback's exact layout is not
 // documented, so it is recognised from the first call (our user_data marks which argument is which).
 [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void RcAudioCb(IntPtr a,IntPtr b,IntPtr c);
 [DllImport("libcapi-network-bluetooth.so.0")] static extern int bt_initialize();
 [DllImport("libcapi-network-bluetooth-tv.so.0")] static extern int bt_hid_set_audio_data_receive_cb(RcAudioCb cb,IntPtr ud);
 [DllImport("libcapi-network-bluetooth-tv.so.0")] static extern int bt_hid_rc_start_sending_voice(string addr);
 [DllImport("libcapi-network-bluetooth-tv.so.0")] static extern int bt_hid_rc_stop_sending_voice(string addr);
 static RcAudioCb rcCb;static bool rcReady;static int rcCalls;static volatile bool rcOn;
 static readonly System.Collections.Concurrent.ConcurrentQueue<byte[]> rcAudio=new System.Collections.Concurrent.ConcurrentQueue<byte[]>();
 static readonly IntPtr rcMark=(IntPtr)0x5A5A;
 static void OnRcAudio(IntPtr a,IntPtr b,IntPtr c){
  try{
   int n=++rcCalls;IntPtr data=IntPtr.Zero;int len=0;string how="";
   long A=(uint)a.ToInt32(),B=(uint)b.ToInt32();bool small(long v)=>v>0&&v<=65536;
   IntPtr st=IntPtr.Zero;
   if(b==rcMark)st=a;                                  // (struct*, user_data)
   else if(c==rcMark){if(A<0x10000)st=b;else if(small(B)){data=a;len=(int)B;how="ptr,len";}else st=a;}
   if(st!=IntPtr.Zero&&(uint)st.ToInt32()>0x10000){
    long f0=(uint)Marshal.ReadInt32(st,0),f1=(uint)Marshal.ReadInt32(st,4);
    if(f0>0x10000&&small(f1)){data=(IntPtr)f0;len=(int)f1;how="struct{ptr,len}";}
    else if(f1>0x10000&&small(f0)){data=(IntPtr)f1;len=(int)f0;how="struct{len,ptr}";}
    if(n<=3)Tlog("rcmic cb#"+n+" a="+A.ToString("x")+" b="+B.ToString("x")+" f0="+f0.ToString("x")+" f1="+f1.ToString("x"));
   }else if(n<=3)Tlog("rcmic cb#"+n+" a="+A.ToString("x")+" b="+B.ToString("x"));
   if(data==IntPtr.Zero||len<=0)return;
   var buf=new byte[len];Marshal.Copy(data,buf,0,len);
   if(n<=3){var hx=new System.Text.StringBuilder();for(int i=0;i<Math.Min(16,len);i++)hx.Append(buf[i].ToString("x2"));Tlog("rcmic "+how+" len="+len+" head="+hx);}
   if(rcOn)rcAudio.Enqueue(buf);
  }catch(Exception x){Tlog("rcmic cb "+x.GetType().Name);}
 }
 static readonly object rcLock=new object();
 // Bluetooth set-up takes ~2.5 s the first time: done when the helper starts, not on the first press.
 static bool RcInit(){
  lock(rcLock){
   if(rcReady)return true;
   try{int i0=bt_initialize();rcCb=OnRcAudio;int i1=bt_hid_set_audio_data_receive_cb(rcCb,rcMark);Tlog("rcmic init bt="+i0+" cb="+i1);rcReady=i1==0;}
   catch(Exception x){Tlog("rcmic init "+x.GetType().Name);}
   return rcReady;
  }
 }
 static byte[] RecordRemote(out bool spoke){
  spoke=false;
  try{
   if(!RcInit())return null;
   while(rcAudio.TryDequeue(out _)){}rcCalls=0;
   rcOn=true;int r=bt_hid_rc_start_sending_voice(null);Tlog("rcmic start "+r);
   if(r!=0){rcOn=false;return null;}
   // Usually the first packet comes within 0.2 s; a remote in Bluetooth power saving can take longer: ask again at
   // 0.8 s and wait up to 2 s before falling back to the TV's microphone. A quick release does not cut this wait.
   var sw=Stopwatch.StartNew();bool again=false;
   while(rcAudio.IsEmpty&&sw.ElapsedMilliseconds<2000){
    if(!again&&sw.ElapsedMilliseconds>800){again=true;try{bt_hid_rc_stop_sending_voice(null);}catch{}int r2=bt_hid_rc_start_sending_voice(null);Tlog("rcmic restart "+r2);}
    System.Threading.Thread.Sleep(10);}
   if(rcAudio.IsEmpty){Tlog("rcmic no audio after "+sw.ElapsedMilliseconds+"ms");try{bt_hid_rc_stop_sending_voice(null);}catch{}rcOn=false;return null;}
   Tlog("rcmic first audio after "+sw.ElapsedMilliseconds+"ms");
   var all=new MemoryStream();var pend=new List<byte>();var clock=Stopwatch.StartNew();
   byte[] res=Capture(()=>{
    while(pend.Count<1600){if(rcAudio.TryDequeue(out var c)){all.Write(c,0,c.Length);pend.AddRange(c);}else{if(clock.ElapsedMilliseconds>12000||assistStop&&pend.Count==0)return null;
     if(assistStop){var tail=pend.ToArray();pend.Clear();return tail;}System.Threading.Thread.Sleep(5);}}
    var o=pend.GetRange(0,1600).ToArray();pend.RemoveRange(0,1600);return o;},"remote",out spoke);
   try{Tlog("rcmic stop "+bt_hid_rc_stop_sending_voice(null)+" bytes="+all.Length+" in "+clock.ElapsedMilliseconds+"ms");}catch{}
   rcOn=false;
   try{File.WriteAllBytes("/tmp/belair-remote.raw",all.ToArray());}catch{}
   return res;
  }catch(Exception x){Tlog("rcmic "+x.GetType().Name+" "+x.Message);rcOn=false;return null;}
 }
 static string Transcribe(byte[] pcm){
  LoadHaConfig();
  var wav=new MemoryStream();var bw=new BinaryWriter(wav);
  bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));bw.Write(36+pcm.Length);bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));bw.Write(16);bw.Write((short)1);bw.Write((short)1);bw.Write(16000);bw.Write(32000);bw.Write((short)2);bw.Write((short)16);
  bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));bw.Write(pcm.Length);bw.Write(pcm);bw.Flush();var bytes=wav.ToArray();
  macUp=MacAwake();
  if(macUp){string t=SttOnce(bytes,macStt,"fr");if(t!=null){assistSttBy=macStt;return t;}macUp=false;}
  // No cloud fallback (Groq's free tier rate-limits): without the Mac there is no transcription.
  assistSttBy=macStt;macDown=true;return null;
 }
 static bool macUp,macDown;
 // One quick question to Home Assistant: is the Mac's Whisper reachable? Its entity turns unavailable while the Mac sleeps.
 static bool MacAwake(){
  string r=HaPostJson("/api/template",JsonSerializer.Serialize(new{template="{{ states('"+macStt+"') != 'unavailable' and states('"+macStt+"') != '' }}"}));
  bool up=(r??"").Trim().Equals("True",StringComparison.OrdinalIgnoreCase);Tlog("assist mac "+(up?"up":"down"));return up;
 }
 static string SttOnce(byte[] bytes,string ent,string lang){
  foreach(var b in haUrls){var sw=Stopwatch.StartNew();try{
   var ct=new ByteArrayContent(bytes);ct.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
   var req=new HttpRequestMessage(HttpMethod.Post,b+"/api/stt/"+ent){Content=ct};req.Headers.TryAddWithoutValidation("X-Speech-Content","format=wav; codec=pcm; sample_rate=16000; bit_rate=16; channel=1; language="+lang);
   using(var resp=HaClient().SendAsync(req).GetAwaiter().GetResult()){string js=resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();Tlog("assist stt "+ent+" "+(int)resp.StatusCode+" "+sw.ElapsedMilliseconds+"ms");
    if(resp.IsSuccessStatusCode)using(var d=JsonDocument.Parse(js)){if(Str(d.RootElement,"result")=="success")return Str(d.RootElement,"text");}}
  }catch(Exception x){Tlog("assist stt "+ent+" "+x.GetType().Name);}}
  return null;
 }
 // "Lance Netflix", "ouvre YouTube", "mets Disney+"…: any app of the Apple TV's list, by name or a usual alias.
 static readonly Regex askApp=new Regex(@"\b(lance[rz]?|ouvre[rz]?|ouvrir|mets|met|mettre|mettez|d[ée]marre[rz]?|va sur|allez sur|affiche[rz]?|passe sur)\b",RegexOptions.IgnoreCase);
 static readonly Dictionary<string,string[]> appAliases=new Dictionary<string,string[]>{
  {"Prime Video",new[]{"prime","amazon"}},{"CANAL+",new[]{"canal","canal plus","mycanal"}},{"france•tv",new[]{"france tv","france televisions","france 2","france 3","france 5"}},
  {"6play 360",new[]{"6play","6 play","six play","m6"}},{"Disney+",new[]{"disney","disney plus"}},{"YouTube",new[]{"you tube","youtube"}},{"TV",new[]{"apple tv plus","application tv","app tv"}},
  {"Musique",new[]{"apple music","musique"}},{"Réglages",new[]{"reglages","parametres"}},{"Molotov",new[]{"molotov"}},{"Free TV",new[]{"free tv","freebox"}}};
 static string NormName(string t){
  t=t.Replace('\u00a0',' ').Replace("•"," ").Replace("+"," plus").ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
  t=new string(t.Where(ch=>System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch)!=System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
  return " "+Regex.Replace(t,@"[^a-z0-9]+"," ").Trim()+" ";
 }
 static string AppCommand(string q,ref bool paused){
  if(!askApp.IsMatch(q)||Regex.IsMatch(q,@"lampe|lumi[èe]re|n[ée]on|volet|chauffage|aspirateur|f[ée]lix|pause|minuteur|alarme|r[ée]veil",RegexOptions.IgnoreCase))return null;
  // a question about an app or a channel ("qu'est-ce qui passe sur Arte ?") never opens it
  if(askGuide.IsMatch(q)||Regex.IsMatch(q,@"^\W*(qu|quoi|quel|quand|est-ce|combien|pourquoi|comment|y a-t-il|il y a)\b|\?\s*$",RegexOptions.IgnoreCase)&&!Regex.IsMatch(q,@"\b(peux|pourrais|veux)[- ]tu\b|tu (peux|pourrais)\b",RegexOptions.IgnoreCase))return null;
  List<string> apps=new List<string>();
  try{string js=HaGet("/api/states/"+atvEntity);if(js!=null)using(var d=JsonDocument.Parse(js))if(d.RootElement.GetProperty("attributes").TryGetProperty("source_list",out var sl))foreach(var a in sl.EnumerateArray())apps.Add(a.GetString());}catch{}
  if(apps.Count==0)return null;
  string nq=NormName(q),best=null;int bestLen=0;
  foreach(var app in apps){
   var names=new List<string>();if(app!="TV")names.Add(app);if(appAliases.TryGetValue(app,out var al))names.AddRange(al);
   foreach(var n in names){string nn=NormName(n);if(nn.Trim().Length>1&&nq.Contains(nn)&&nn.Length>bestLen){best=app;bestLen=nn.Length;}}
  }
  if(best==null)return null;
  pendingRemap.Enqueue("atv:"+best);paused=false;assistBy="apple tv";
  Tlog("assist app "+best);
  return best.Replace('\u00a0',' ')+" s’ouvre sur l’Apple TV.";
 }
 // Play and pause go straight to the Apple TV, without any agent: "lecture", "remets la vidéo", "pause", "stop"…
 // (paused is cleared for a pause, so the end of the listening does not resume it).
 static readonly Regex mediaPlay=new Regex(@"\b(lecture|play|reprends?|continue)\b|\b(relance|remets?|red[ée]marre)\b.{0,12}\b(lecture|vid[ée]o|film|s[ée]rie|t[ée]l[ée]|tv|youtube)\b",RegexOptions.IgnoreCase),
  mediaPause=new Regex(@"\b(pause|stop)\b|\barr[eê]te\w*\b.{0,12}\b(lecture|vid[ée]o|film|s[ée]rie|t[ée]l[ée]|tv|youtube)\b",RegexOptions.IgnoreCase);
 static string MediaCommand(string heard,ref bool paused){
  if(heard.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>8)return null;
  string act=mediaPause.IsMatch(heard)?"media_pause":mediaPlay.IsMatch(heard)?"media_play":null;if(act==null)return null;
  HaPost("/api/services/media_player/"+act,"{\"entity_id\":\"media_player.appletv_appletv\"}");
  paused=false;assistBy="apple tv";Tlog("assist media "+act);
  return act=="media_play"?"Lecture reprise.":"Mis en pause.";
 }
 // Tools tried before any agent, each with its rich card: what is playing, the weather, stock quotes, films.
 // Anything about the home goes to the agents (Home Assistant, then Qwen with its tools); any other question
 // goes to Qwen directly, as a plain chat.
 static volatile AssistModule assistModule;
 const string macHost="mac.local",macModel="qwen3.6:35b-mlx";
 static readonly CultureInfo fr=CultureInfo.GetCultureInfo("fr-FR");
 static readonly Regex
  askPlaying=new Regex(@"(qu.est.ce qu|c.est quoi|quel(le)?|je regarde quoi|on regarde quoi).{0,40}\b(regard\w*|passe|joue|[ée]cout\w*|vid[ée]o|cha[îi]ne|programme)\b",RegexOptions.IgnoreCase),
  askWeather=new Regex(@"m[ée]t[ée]o|\bpleu|pluie|neige|parapluie|\bsoleil\b|pr[ée]vision|\btemps\b.{0,20}\b(fait|demain|dehors|ce soir|aujourd)|(fait|fera)[- ]il (chaud|froid|beau)|temp[ée]rature (dehors|ext[ée]rieure|demain|[àa] paris)|\bdehors\b",RegexOptions.IgnoreCase),
  askMarkets=new Regex(@"\bbourse\b|\bcac\b|nasdaq|\bs&p\b|dow jones|\bactions?\b|\bcours (de|du|d.)|\bbitcoin\b|\bmarch[ée]s?\b|euro.?dollar|\bnvidia\b|\bapple\b.{0,10}\b(cours|action)",RegexOptions.IgnoreCase),
  askTransit=new Regex(@"\b(m[ée]tro|rer|bus|tram|transilien|train)\b.{0,40}\b(prochain|passe|arrive|horaire|quand|dans combien)|\b(prochain|prochains)\b.{0,12}\b(m[ée]tro|rer|bus|tram|train|transilien)",RegexOptions.IgnoreCase),
  askFilms=new Regex(@"\bfilms?\b|\bs[ée]ries?\b|cin[ée]ma|\bacteur|\bactrice|r[ée]alisateur|quoi regarder|regarder ce soir|\bnetflix\b|\bdocumentaire|o[uù] (?:je peux |on peut |puis-je |est-ce que je peux )?(?:regarder|voir|trouver|streamer)\b|\bla note (?:de|d['’]|du)\b|\bimdb\b|(?:conseil|recommand|sugg[eè]r|propos)\w*[- ]+(?:moi|nous)\b.{0,40}\b(?:regarder|voir|truc|chose|thriller|polar|com[ée]die|horreur|science-fiction|sf|western|drame|policier|romance|action|animation|anim[ée]|documentaire|blockbuster|classique|p[ée]pite)|\b(?:thriller|polar|blockbuster|sitcom|dessins? anim[ée]s?)s?\b|dans le genre de|\b[àa] (?:regarder|voir)\b",RegexOptions.IgnoreCase),
  askHome=new Regex(@"\blampe|lumi[èe]re|\ballume|[ée]tein[st]?\b|\bvolets?\b|\bstores?\b|\bn[ée]on\b|\bspots?\b|temp[ée]rature (dans|du|de la|de l)|humidit|\bchambre\b|\bsalon\b|\bcuisine\b|salle de bain|toilettes|\bcouloir\b|\bbureau\b|f[ée]lix|aspirat|m[ée]nage|\bsc[èe]ne\b|bonne nuit|chauffage|\bprise\b|ruban|backlight|\btv\b|t[ée]l[ée]",RegexOptions.IgnoreCase);
 static string AssistTools(string q){
  try{
   bool outside=Regex.IsMatch(q,@"dehors|ext[ée]rieur|demain|ce soir|semaine|week|m[ée]t[ée]o|\b[àa] [A-ZÀ-Ý]",RegexOptions.IgnoreCase);
   string tool=askRecipe.IsMatch(q)||askHowCook.IsMatch(q)&&RecipeHit(q)?"recettes":askGuide.IsMatch(q)?"guide":askRoute.IsMatch(q)&&RoutePlaces(q,out _,out _)?"route":askTransit.IsMatch(q)?"transit":askAgenda.IsMatch(q)?"agenda":askHomeInfo.IsMatch(q)&&!(outside&&Regex.IsMatch(q,@"temp[ée]rature|chaud|froid|degr",RegexOptions.IgnoreCase))?"home":
    askPlaying.IsMatch(q)?"playing":askWeather.IsMatch(q)&&!Regex.IsMatch(q,@"temp[ée]rature (dans|du|de la|de l)",RegexOptions.IgnoreCase)?"weather":
    askMarkets.IsMatch(q)?"markets":askNews.IsMatch(q)?"news":askSports.IsMatch(q)&&(Regex.IsMatch(q,@"classement|ligue|league|liga|serie a|bundesliga",RegexOptions.IgnoreCase)||FindTeam(q)!=null)?"sports":
    askFilms.IsMatch(q)?"films":askWho.IsMatch(q)?"wiki":null;
   if(tool==null&&lastTool=="route"&&(DateTime.UtcNow-lastToolAt).TotalMinutes<3&&q.Split(' ').Length<=10&&Regex.IsMatch(q,@"\b(rue|avenue|boulevard|bd|place|gare|station|porte|quai|all[ée]e)\b|\s[àa]\s+[A-ZÀ-Ý]",RegexOptions.IgnoreCase)){
    q="combien de temps pour aller "+Regex.Replace(q,@"^(?:non|oui|plut[oô]t|je veux dire|c.est|en fait)[ ,]+","",RegexOptions.IgnoreCase);if(RoutePlaces(q,out _,out _)){tool="route";Tlog("assist follow-up route: "+q);}}
   if(tool==null){string fq=FollowUpQuery(q,out string ft);if(fq!=null){Tlog("assist follow-up "+ft+": "+fq);q=fq;tool=ft;}}
   if(tool==null)return null;
   var sw=Stopwatch.StartNew();
   string a=tool=="recettes"?ToolRecipes(q):tool=="route"?ToolRoute(q):tool=="transit"?ToolTransit(q):tool=="playing"?ToolPlaying():tool=="weather"?ToolWeather(q):tool=="markets"?ToolMarkets(q):tool=="guide"?ToolGuide(q):tool=="agenda"?ToolAgenda(q):
    tool=="home"?ToolHome(q):tool=="news"?ToolNews(q):tool=="sports"?ToolSports(q):tool=="wiki"?ToolWiki(q):(ToolScreen(q)??ToolFilms(q));
   Tlog("assist tool "+tool+" "+(a!=null?"ok":"none")+" "+sw.ElapsedMilliseconds+"ms"+(assistModule!=null?" card="+assistModule.Kind:""));
   if(a!=null){lastTool=tool;lastToolQ=q;lastToolAt=DateTime.UtcNow;if(tool=="transit"&&assistModule!=null)lastStation=assistModule.Title;}
   return a;
  }catch(Exception x){Tlog("assist tool "+x.GetType().Name+" "+x.Message);}
  return null;
 }
 // Next departures at any station (paris-mobilites.fr: station search, then real-time departures). The line asked
 // for ("métro 6", "RER A", "bus 56") filters them; without a station, Bel-Air.
 static string ToolTransit(string q){
  string mode=Regex.IsMatch(q,@"\brer\b",RegexOptions.IgnoreCase)?"rer":Regex.IsMatch(q,@"\bbus\b",RegexOptions.IgnoreCase)?"bus":Regex.IsMatch(q,@"\btram",RegexOptions.IgnoreCase)?"tram":Regex.IsMatch(q,@"\b(train|transilien)\b",RegexOptions.IgnoreCase)?"train":"metro";
  var lm=Regex.Match(q,@"\b(?:m[ée]tro|ligne|rer|bus|tram|tramway)\s+(?:num[ée]ro\s+)?([0-9]{1,3}[ab]?|[a-e]\b|t\s?[0-9]{1,2}[ab]?)",RegexOptions.IgnoreCase);
  string line=lm.Success?lm.Groups[1].Value.Replace(" ","").ToUpperInvariant():"";
  string qs=lm.Success?q.Remove(lm.Index,lm.Length):q;
  var sm=Regex.Match(qs,@"\b(?:[àa]|au|aux|de|du|depuis|station|gare(?: de)?|arr[eê]t)\s+((?:la |le |l.)?[A-ZÀ-Ýa-zà-ÿ0-9' -]{2,40})\s*[?.!]*$",RegexOptions.IgnoreCase);
  string station=sm.Success?Regex.Replace(sm.Groups[1].Value.Trim(),@"^(la|le|l.)\s*","",RegexOptions.IgnoreCase):"";
  station=Regex.Replace(station,@"\b(m[ée]tro|rer|bus|ligne|direction)\b.*$","",RegexOptions.IgnoreCase).Trim();
  string slug="bel-air-paris",label="Bel-Air";
  using(var c=WebClient(8)){
   if(station.Length>=2){
    try{string js=c.GetStringAsync("https://paris-mobilites.fr/api_map_search.php?q="+Uri.EscapeDataString(station)).GetAwaiter().GetResult();
     using(var d=JsonDocument.Parse(js)){JsonElement pick=default;bool got=false;
      foreach(var x in d.RootElement.GetProperty("results").EnumerateArray()){if(Str(x,"cat")!="stop")continue;string lt=Str(x,"ltype").ToLowerInvariant(),sub=Str(x,"sublabel");
       bool fits=mode=="rer"?sub.Contains("RER"):mode=="bus"?true:mode=="metro"?lt=="metro":true;
       if(!got||fits&&!(Str(pick,"ltype").ToLowerInvariant()=="metro"&&mode=="metro")){if(fits||!got){pick=x;got=true;}if(fits)break;}}
      if(got){slug=Str(pick,"slug");label=Str(pick,"label");}else return "Je ne trouve pas la station « "+station+" ».";}}
    catch(Exception x){Tlog("assist transit search "+x.GetType().Name);return null;}
   }
   string nj;try{nj=c.GetStringAsync("https://paris-mobilites.fr/api_map_next.php?slug="+Uri.EscapeDataString(slug)).GetAwaiter().GetResult();}catch(Exception x){Tlog("assist transit next "+x.GetType().Name);return null;}
   var rows=new List<TransitRow>();
   using(var d=JsonDocument.Parse(nj)){
    if(d.RootElement.TryGetProperty("next",out var nx)&&nx.ValueKind==JsonValueKind.Array)foreach(var x in nx.EnumerateArray()){
     if(x.TryGetProperty("canceled",out var cc)&&cc.ValueKind==JsonValueKind.True)continue;
     string route=Str(x,"route"),ln=Str(x,"line");
     bool modeOk=mode=="rer"?route.StartsWith("rer"):mode=="bus"?route.StartsWith("bus")||route.StartsWith("noctilien"):mode=="tram"?route.StartsWith("tram"):mode=="train"?route.StartsWith("train")||route.StartsWith("transilien"):route.StartsWith("metro");
     if(!modeOk&&!(line!=""&&mode=="metro"))continue;
     if(line!=""&&!string.Equals(ln,line,StringComparison.OrdinalIgnoreCase)&&!string.Equals(ln.Replace("T",""),line.Replace("T",""),StringComparison.OrdinalIgnoreCase))continue;
     string dest=Str(x,"destination");int min=x.TryGetProperty("minutes",out var mi)&&mi.ValueKind==JsonValueKind.Number?Math.Max(0,mi.GetInt32()):-1;if(min<0)continue;
     var row=rows.FirstOrDefault(rw=>rw.Line==Str(x,"lineLabel")&&rw.Destination==dest);
     if(row==null){if(rows.Count>=5)continue;row=new TransitRow{Line=Str(x,"lineLabel"),Color=Str(x,"color"),TextColor=Str(x,"textColor"),Destination=dest};rows.Add(row);}
     if(row.Minutes.Count<3)row.Minutes.Add(min);
    }
   }
   assistBy="transports";
   string what=mode=="rer"?"RER":mode=="bus"?"bus":mode=="tram"?"tram":mode=="train"?"train":"métro";
   if(rows.Count==0)return "Aucun "+what+(line!=""?" "+line:"")+" annoncé à "+label+" pour le moment.";
   assistModule=new AssistModule{Kind="transit",Title=label,Transit=rows};
   var f=rows[0];string w(int m)=>m==0?"à quai":m==1?"dans 1 minute":"dans "+m+" minutes";
   return "À "+label+", prochain "+f.Line+" vers "+f.Destination+" "+w(f.Minutes[0])+(f.Minutes.Count>1?", puis "+(f.Minutes[1]==0?"à quai":f.Minutes[1]+" min"):"")+".";
  }
 }
 static string ToolPlaying(){
  string js=HaGet("/api/states/media_player.appletv_appletv");if(js==null)return null;
  using(var d=JsonDocument.Parse(js)){
   var r=d.RootElement;string st=Str(r,"state");var a=r.GetProperty("attributes");
   string app=Str(a,"app_name"),title=Str(a,"media_title"),artist=Str(a,"media_artist"),series=Str(a,"media_series_title");
   double dur=a.TryGetProperty("media_duration",out var du)&&du.ValueKind==JsonValueKind.Number?du.GetDouble():0,pos=a.TryGetProperty("media_position",out var po)&&po.ValueKind==JsonValueKind.Number?po.GetDouble():0;
   if(a.TryGetProperty("media_position_updated_at",out var pu)&&st=="playing"&&DateTime.TryParse(pu.GetString(),null,DateTimeStyles.RoundtripKind,out var at))pos+=(DateTime.UtcNow-at.ToUniversalTime()).TotalSeconds;
   assistBy="apple tv";
   if(st=="off"||st=="standby"||title==""&&app==""){return "Rien n’est en lecture sur l’Apple TV.";}
   string who=series!=""?series:artist;
   assistModule=new AssistModule{Kind="playing",Title=title!=""?title:app,Sub=(who!=""?who+" · ":"")+(app!=""?app:"Apple TV")+(st=="paused"?" · en pause":""),Progress=dur>0?Math.Max(0,Math.Min(1,pos/dur)):-1,
    Extra=dur>0?Clock(pos)+" / "+Clock(dur):""};
   return title!=""?"Tu regardes « "+title+" »"+(who!=""?" de "+who:"")+(app!=""?" sur "+app:"")+".":"L’Apple TV est sur "+app+".";
  }
 }
 static string Clock(double sec){var t=TimeSpan.FromSeconds(Math.Max(0,sec));return t.TotalHours>=1?((int)t.TotalHours)+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00"):t.Minutes+":"+t.Seconds.ToString("00");}
 static string ToolWeather(string q){
  // a place named after "à / de / pour / sur…" (Whisper capitalises it): geocoded by Open-Meteo; otherwise home
  string place="",at="",dept="";
  var dm=Regex.Match(q,@"\s+dans\s+(?:le |la |l['’]|les )?(?:d[ée]partement\s+(?:du |de la |de l['’]|des |de |d['’])?)?(?<d>[A-ZÀ-Ý][\wÀ-ÿ'’-]*(?:[ -][\wÀ-ÿ'’-]+){0,3})\s*[?.!]*$");
  if(dm.Success&&!Regex.IsMatch(dm.Groups["d"].Value,@"^(Paris|Bel)",RegexOptions.IgnoreCase)){dept=dm.Groups["d"].Value;q=q.Remove(dm.Index);}
  var pm=Regex.Match(q,@"\b(?:[àa]|au|aux|en|sur|pour|de|du|vers)\s+((?:[A-ZÀ-Ý][\wÀ-ÿ'’-]*)(?:[ -](?:[A-ZÀ-Ý][\wÀ-ÿ'’-]*|sur|en|de|la|le|les))*)");
  for(var mm=pm;mm.Success;mm=mm.NextMatch()){string c=mm.Groups[1].Value.Trim();if(!Regex.IsMatch(c,@"^(Paris|Bel[- ]Air|Ici|Demain|Aujourd)",RegexOptions.IgnoreCase))place=c;}
  WeatherSummary w=null;
  if(place!=""&&dept!=""&&TownInDepartment(place,dept,out double tla,out double tlo,out string tn)){at=tn;w=FetchWeatherOpenMeteo(tla,tlo,"Europe/Paris");}
  if(place!=""&&w==null){
   try{using(var c=WebClient(6)){string gj=c.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=1&language=fr&name="+Uri.EscapeDataString(place)).GetAwaiter().GetResult();
    using(var d=JsonDocument.Parse(gj)){if(d.RootElement.TryGetProperty("results",out var res)&&res.GetArrayLength()>0){var g=res[0];at=Str(g,"name");string tz=Str(g,"timezone");
     w=FetchWeatherOpenMeteo(g.GetProperty("latitude").GetDouble(),g.GetProperty("longitude").GetDouble(),tz!=""?tz:"auto");}
     else return "Je ne trouve pas « "+place+" ».";}}}
   catch(Exception x){Tlog("assist geocode "+x.GetType().Name);}
  }
  if(w==null){w=FetchWeather();at="";}
  if(w==null||w.Days.Count==0)return null;
  assistBy="météo";assistModule=new AssistModule{Kind="weather",Weather=w,Title=at!=""?at:"Paris 12e"};
  string pre=at!=""?"À "+at+", ":"";
  // The period asked: one day (aujourd'hui, demain, après-demain, a weekday) or several (le week-end, la semaine).
  DateTime d0=DateTime.TryParse(w.Days[0].Date,out var dd0)?dd0:DateTime.Today;int nd=w.Days.Count;
  int focus=-1,from=-1,to=-1;string label="";
  string[] wd={"dimanche","lundi","mardi","mercredi","jeudi","vendredi","samedi"};
  var wm=Regex.Match(q,@"\b(lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche)\b",RegexOptions.IgnoreCase);
  if(Regex.IsMatch(q,@"apr[eè]s[- ]demain",RegexOptions.IgnoreCase)){focus=2;label="après-demain";}
  else if(Regex.IsMatch(q,@"\bdemain\b",RegexOptions.IgnoreCase)){focus=1;label="demain";}
  else if(Regex.IsMatch(q,@"week[- ]?end|weekend",RegexOptions.IgnoreCase)){int sat=(6-(int)d0.DayOfWeek+7)%7;if(d0.DayOfWeek==DayOfWeek.Sunday){from=0;to=0;}else{from=sat;to=sat+1;}label="ce week-end";}
  else if(Regex.IsMatch(q,@"semaine|prochains jours|7 jours|sept jours|jours qui viennent",RegexOptions.IgnoreCase)){from=0;to=nd-1;label="cette semaine";}
  else if(wm.Success){focus=(Array.IndexOf(wd,wm.Value.ToLowerInvariant())-(int)d0.DayOfWeek+7)%7;label=wm.Value.ToLowerInvariant();}
  else if(Regex.IsMatch(q,@"aujourd|journ[ée]e|ce matin|cet apr[eè]s",RegexOptions.IgnoreCase)){focus=0;label="aujourd’hui";}
  if(focus>=nd){return pre+"je n’ai les prévisions que pour les "+nd+" prochains jours.";}
  to=Math.Min(to,nd-1);
  Func<int,string> dayName=i=>i==0?"aujourd’hui":i==1?"demain":(d0.AddDays(i)).ToString("dddd",fr);
  Func<WeatherDay,string> rainTxt=d=>int.TryParse(d.Rain.TrimEnd('%'),out int rp)&&rp>=30?", pluie "+rp+" %":"";
  bool rainQ=Regex.IsMatch(q,@"pleu|pluie|parapluie",RegexOptions.IgnoreCase);
  if(focus>=0){
   assistModule.Extra="day:"+focus;
   var d=w.Days[focus];string nm=dayName(focus);if(label!=""&&label!=nm&&focus>1)nm=label;
   string head=char.ToUpper(nm[0])+nm.Substring(1);if(pre!="")head=pre+nm;
   if(rainQ){int.TryParse(d.Rain.TrimEnd('%'),out int rp);return head+(rp>=50?" : oui, pluie probable ("+rp+" %).":rp>=25?" : risque de pluie modéré ("+rp+" %).":" : pas de pluie prévue"+(d.Rain!=""?" ("+d.Rain.Replace("%"," %")+")":"")+".");}
   return head+" : "+d.Condition.ToLower(fr)+", de "+d.Low+" à "+d.High+rainTxt(d)+"."+(focus==0?" Actuellement "+w.Temperature+".":"");
  }
  if(from>=0){
   assistModule.Extra="span:"+from+"-"+to;assistModule.Sub=label;
   var range=Enumerable.Range(from,to-from+1).ToList();
   string head=pre!=""?pre+label:char.ToUpper(label[0])+label.Substring(1);
   if(range.Count<=2)return head+" : "+string.Join(" ; ",range.Select(i=>dayName(i)+" "+w.Days[i].Condition.ToLower(fr)+", "+w.Days[i].Low+" à "+w.Days[i].High+rainTxt(w.Days[i])))+".";
   var wet=range.Where(i=>int.TryParse(w.Days[i].Rain.TrimEnd('%'),out int rp)&&rp>=50).Select(dayName).ToList();
   int lo=range.Min(i=>int.TryParse(w.Days[i].Low.TrimEnd('°'),out int v)?v:99),hi=range.Max(i=>int.TryParse(w.Days[i].High.TrimEnd('°'),out int v)?v:-99);
   return head+" : entre "+lo+"° et "+hi+"°. "+(wet.Count==0?"Pas de jour vraiment pluvieux.":"Pluie probable "+string.Join(", ",wet)+".");
  }
  bool tonight=Regex.IsMatch(q,@"ce soir|cette nuit",RegexOptions.IgnoreCase);
  if(rainQ){
   var wet=w.Hours.Take(12).FirstOrDefault(h=>int.TryParse(h.Precipitation.TrimEnd('%'),out int p)&&p>=40);
   return pre+(wet!=null?"oui, de la pluie est probable vers "+wet.Time.Replace(":00","h")+" ("+wet.Precipitation+").":"pas de pluie prévue dans les prochaines heures.");
  }
  if(tonight){var h=w.Hours.FirstOrDefault(x=>x.Time.StartsWith("21"))??w.Hours.LastOrDefault();if(h!=null)return pre+"ce soir : "+h.Temperature+", "+WeatherDescription(h.Code).ToLower(fr)+".";}
  return pre+(pre!=""?"actuellement ":"Actuellement ")+w.Temperature+", "+w.Condition.ToLower(fr)+". Aujourd’hui entre "+w.Days[0].Low+" et "+w.Days[0].High+".";
 }
 static readonly string[][] knownTickers={
  new[]{"cac","^FCHI","CAC 40"},new[]{"euro stoxx","^STOXX50E","Euro Stoxx 50"},new[]{"s&p","^GSPC","S&P 500"},new[]{"nasdaq","^NDX","Nasdaq 100"},new[]{"dow jones","^DJI","Dow Jones"},
  new[]{"bitcoin","BTC-EUR","Bitcoin"},new[]{"ethereum","ETH-EUR","Ethereum"},new[]{"euro dollar","EURUSD=X","EUR/USD"},new[]{"euro-dollar","EURUSD=X","EUR/USD"},new[]{"l'or","GC=F","Or · once"},
  new[]{"nvidia","NVDA","NVIDIA"},new[]{"apple","AAPL","Apple"},new[]{"google","GOOGL","Alphabet"},new[]{"alphabet","GOOGL","Alphabet"},new[]{"amd","AMD","AMD"},new[]{"micron","MU","Micron"},
  new[]{"tesla","TSLA","Tesla"},new[]{"microsoft","MSFT","Microsoft"},new[]{"amazon","AMZN","Amazon"},new[]{"meta","META","Meta"},new[]{"lvmh","MC.PA","LVMH"},new[]{"airbus","AIR.PA","Airbus"},
  new[]{"total","TTE.PA","TotalEnergies"},new[]{"bnp","BNP.PA","BNP Paribas"},new[]{"hermès","RMS.PA","Hermès"},new[]{"hermes","RMS.PA","Hermès"},new[]{"l'oréal","OR.PA","L’Oréal"},new[]{"sanofi","SAN.PA","Sanofi"},new[]{"sandisk","SNDK","SanDisk"}};
 static string ToolMarkets(string q){
  string low=q.ToLowerInvariant();var picks=knownTickers.Where(t=>low.Contains(t[0])).GroupBy(t=>t[1]).Select(g=>g.First()).Take(4).ToList();
  if(picks.Count==0){
   var m=Regex.Match(q,@"(?:action|cours|bourse)\s+(?:de\s+|du\s+|d.|des\s+)?([A-Za-zÀ-ÿ0-9 .&-]{2,30})",RegexOptions.IgnoreCase);
   string name=m.Success?m.Groups[1].Value.Trim().TrimEnd('?','.',' '):"";
   if(name!=""&&!Regex.IsMatch(name,@"^(aujourd|en ce moment|maintenant|la bourse|les march)",RegexOptions.IgnoreCase)){var hit=YahooSearch(name);if(hit!=null)picks.Add(hit);}
  }
  if(picks.Count==0)picks=knownTickers.Where(t=>t[1]=="^FCHI"||t[1]=="^STOXX50E"||t[1]=="^GSPC"||t[1]=="^NDX").GroupBy(t=>t[1]).Select(g=>g.First()).ToList();
  var tasks=picks.Select(t=>Task.Run(()=>FetchQuote(t[1],t[2]))).ToArray();Task.WaitAll(tasks,9000);
  var quotes=tasks.Where(t=>t.IsCompleted&&t.Result!=null).Select(t=>t.Result).ToList();if(quotes.Count==0)return null;
  assistBy="bourse";assistModule=new AssistModule{Kind="markets",Quotes=quotes};
  var a=quotes[0];double pct=BPct(a);
  string first=a.Name+" : "+Price(a)+", "+(pct>=0?"+":"")+pct.ToString("0.0#",fr)+" % sur la séance.";
  return quotes.Count==1?first:first+(quotes.Count>1?" "+string.Join(", ",quotes.Skip(1).Select(x=>x.Name+" "+(BPct(x)>=0?"+":"")+BPct(x).ToString("0.0",fr)+" %"))+".":"");
 }
 static string Price(MarketQuote q){string cur=q.Currency=="EUR"?" €":q.Currency=="USD"?" $":"";if(q.Symbol.StartsWith("^"))cur=" pts";if(q.Symbol.EndsWith("=X"))cur="";return q.Price.ToString(q.Price>=1000?"#,##0":q.Price>=10?"#,##0.00":"0.0000",fr)+cur;}
 static string[] YahooSearch(string name){
  try{using(var c=WebClient(6)){string js=c.GetStringAsync("https://query2.finance.yahoo.com/v1/finance/search?q="+Uri.EscapeDataString(name)+"&quotesCount=3&newsCount=0").GetAwaiter().GetResult();
   using(var d=JsonDocument.Parse(js))foreach(var x in d.RootElement.GetProperty("quotes").EnumerateArray()){string sym=Str(x,"symbol");if(sym=="")continue;string nm=Str(x,"shortname");return new[]{name,sym,nm!=""?nm:sym};}}}
  catch(Exception x){Tlog("assist yahoo search "+x.GetType().Name);}
  return null;
 }
 static MarketQuote FetchQuote(string sym,string name){
  try{using(var c=WebClient(8)){
   string js=c.GetStringAsync("https://query1.finance.yahoo.com/v8/finance/chart/"+Uri.EscapeDataString(sym)+"?range=1d&interval=15m").GetAwaiter().GetResult();
   using(var d=JsonDocument.Parse(js)){var res=d.RootElement.GetProperty("chart").GetProperty("result")[0];var meta=res.GetProperty("meta");
    var q=new MarketQuote{Symbol=sym,Name=name,Price=meta.GetProperty("regularMarketPrice").GetDouble(),Currency=Str(meta,"currency")};
    if(meta.TryGetProperty("chartPreviousClose",out var pv)&&pv.ValueKind==JsonValueKind.Number)q.Previous=pv.GetDouble();
    try{foreach(var v in res.GetProperty("indicators").GetProperty("quote")[0].GetProperty("close").EnumerateArray())if(v.ValueKind==JsonValueKind.Number)q.Points.Add(v.GetDouble());}catch{}
    return q;}}}
  catch(Exception x){Tlog("assist quote "+sym+" "+x.GetType().Name);return null;}
 }
 // Films: Qwen names the titles (and writes the sentence); posters, years and directors come from English Wikipedia
 // for films and from the iTunes catalogue for series (each the other's fallback).
 static string ToolFilms(string q){
  string sys="Tu es un expert cinéma et séries. Nous sommes le "+DateTime.Now.ToString("d MMMM yyyy",fr)+". Réponds en JSON uniquement : "+
   "{\"reponse\": \"une ou deux phrases en français, sans markdown\", \"titres\": [{\"titre\": \"titre original ou français\", \"annee\": 2020, \"type\": \"film\" ou \"serie\"}]} "+
   "avec 1 à 3 titres pertinents (ceux dont parle la question, ou tes suggestions).";
  string js=OllamaChat(new[]{new[]{"system",sys},new[]{"user",q}},true,300);if(js==null)return null;
  string answer;var films=new List<FilmCard>();var wanted=new List<Tuple<string,string,string>>();
  using(var d=JsonDocument.Parse(js)){var r=d.RootElement;answer=Str(r,"reponse");
   if(r.TryGetProperty("titres",out var ts)&&ts.ValueKind==JsonValueKind.Array)foreach(var t in ts.EnumerateArray().Take(3)){
    string y=t.TryGetProperty("annee",out var an)?(an.ValueKind==JsonValueKind.Number?an.GetInt32().ToString():an.GetString()??""):"";
    wanted.Add(Tuple.Create(Str(t,"titre"),y,Str(t,"type")));}}
  var tasks=wanted.Where(w=>w.Item1!="").Select(w=>Task.Run(()=>FilmLookup(w.Item1,w.Item2,w.Item3=="serie"))).ToArray();Task.WaitAll(tasks,8000);
  foreach(var t in tasks)if(t.IsCompleted&&t.Result!=null)films.Add(t.Result);
  assistBy=macModel;assistWeb=false;
  if(films.Count>0)assistModule=new AssistModule{Kind="films",Films=films};
  return answer!=""?answer:null;
 }
 static FilmCard FilmLookup(string title,string year,bool series){
  var card=series?ITunesFilm(title,year,true):WikiFilm(title,year,false);
  if(card.Poster=="")card=Merge(card,series?WikiFilm(title,year,true):ITunesFilm(title,year,false));
  using(var c=WebClient(8))card.Poster=ResolvePoster(c,card.Poster,"",card.Title,card.Year,series);
  return card;
 }
 static FilmCard Merge(FilmCard a,FilmCard b){if(a.Poster==""&&b.Poster!="")a.Poster=b.Poster;if(a.Year=="")a.Year=b.Year;if(a.Genre=="")a.Genre=b.Genre;return a;}
 static FilmCard WikiFilm(string title,string year,bool series){
  var card=new FilmCard{Title=title,Year=year};
  try{using(var c=WebClient(6)){
   string sq=title+(series?" TV series":" "+year+" film");
   using(var d=JsonDocument.Parse(c.GetStringAsync("https://en.wikipedia.org/w/rest.php/v1/search/page?q="+Uri.EscapeDataString(sq)+"&limit=1").GetAwaiter().GetResult())){
    var pages=d.RootElement.GetProperty("pages");if(pages.GetArrayLength()==0)return card;string key=Str(pages[0],"key");
    using(var sm=JsonDocument.Parse(c.GetStringAsync("https://en.wikipedia.org/api/rest_v1/page/summary/"+Uri.EscapeDataString(key)).GetAwaiter().GetResult())){
     var root=sm.RootElement;string desc=Str(root,"description");
     if(!Regex.IsMatch(desc,@"film|series|television|miniseries",RegexOptions.IgnoreCase))return card;
     var y=Regex.Match(desc,@"\b(19|20)\d{2}\b");if(y.Success)card.Year=y.Value;
     var by=Regex.Match(desc,@"\bby (.+)$");if(by.Success)card.Genre=by.Groups[1].Value;
     if(root.TryGetProperty("thumbnail",out var th))card.Poster=Str(th,"source");
    }}}}
  catch(Exception x){Tlog("assist wiki "+x.GetType().Name);}
  return card;
 }
 static FilmCard ITunesFilm(string title,string year,bool series){
  var card=new FilmCard{Title=title,Year=year};
  try{using(var c=WebClient(6)){
   string url="https://itunes.apple.com/search?term="+Uri.EscapeDataString(title)+"&country=fr&lang=fr_fr&limit=5&media="+(series?"tvShow&entity=tvSeason":"movie&entity=movie");
   using(var d=JsonDocument.Parse(c.GetStringAsync(url).GetAwaiter().GetResult())){
    JsonElement best=default;bool found=false;
    foreach(var x in d.RootElement.GetProperty("results").EnumerateArray()){if(!found){best=x;found=true;}if(year!=""&&Str(x,"releaseDate").StartsWith(year)){best=x;break;}}
    if(found){string nm=Str(best,series?"collectionName":"trackName");if(nm!="")card.Title=Regex.Replace(nm,@",? ?(Saison|Season) \d+.*$","");
     string rd=Str(best,"releaseDate");if(rd.Length>=4)card.Year=rd.Substring(0,4);card.Genre=Str(best,"primaryGenreName");
     string art=Str(best,"artworkUrl100");if(art!="")card.Poster=Regex.Replace(art,@"\d+x\d+bb",series?"400x400bb":"400x600bb");}
   }}}
  catch(Exception x){Tlog("assist itunes "+x.GetType().Name);}
  return card;
 }
 // Qwen on the Mac, straight through Ollama: plain questions, and the film titles above. Follow-ups within 3 minutes
 // keep the last exchanges.
 static string ChatDirect(string q){
  var msgs=new List<string[]>{new[]{"system","Tu es l’assistant IA de la télévision du salon, dans un appartement à Paris. Nous sommes le "+DateTime.Now.ToString("dddd d MMMM yyyy, HH:mm",fr)+
   ". Réponds en français, de façon naturelle et précise, comme un assistant de chat : en général 1 à 4 phrases, plus si la question le demande. Pas de markdown, pas de listes à puces, pas d’emoji."}};
  string notes=NotesForPrompt();if(notes!=null)msgs.Add(new[]{"system",notes});
  string web=null;
  if(NeedsWeb(q)){assistUi.Enqueue(new[]{assistHeardTop,"Je cherche sur le web…","2",runGen});web=WebContext(q);}
  if(web!=null)msgs.Add(new[]{"system","Voici une recherche web faite à l’instant pour cette question. Ces informations sont plus récentes que tes connaissances : appuie-toi dessus en priorité pour les faits (noms, dates, chiffres, résultats) et ignore ce qui n’a pas de rapport. Si elles ne répondent pas, dis ce que tu sais en précisant que ce n’est peut-être pas à jour. Ne cite pas les sites.\n\n"+web});
  // the conversation so far, tools' answers included, so follow-ups ("et pourquoi ?") make sense
  foreach(var h in Recent().Skip(Math.Max(0,Recent().Count-6))){msgs.Add(new[]{"user",h[0]});msgs.Add(new[]{"assistant",h[1]});}
  msgs.Add(new[]{"user",q});
  assistWeb=web!=null;
  string a=OllamaStream(msgs.ToArray(),500,p=>{assistBy=macModel;assistUi.Enqueue(new[]{assistHeardTop,p.Trim()+" …","3",runGen});});
  if(string.IsNullOrWhiteSpace(a))return null;
  a=a.Trim();
  assistBy=macModel;
  return a;
 }
 // Web search for questions of fact (DuckDuckGo's HTML page, no key): the first results' titles and snippets.
 static bool assistWeb;

 // The answer as it is written, shown on the card every ~0.4 s: the first words appear within a second.
 static string OllamaStream(string[][] msgs,int max,Action<string> partial){
  var sw=Stopwatch.StartNew();long first=-1;
  try{using(var c=WebClient(40)){
   var body=new Dictionary<string,object>{{"model",macModel},{"stream",true},{"think",false},{"keep_alive",-1},
    {"messages",msgs.Select(m=>new Dictionary<string,string>{{"role",m[0]},{"content",m[1]}}).ToArray()},{"options",new Dictionary<string,object>{{"num_predict",max},{"temperature",0.5}}}};
   var req=new HttpRequestMessage(HttpMethod.Post,"http://"+macHost+":11434/api/chat"){Content=new StringContent(JsonSerializer.Serialize(body),System.Text.Encoding.UTF8,"application/json")};
   using(var resp=c.SendAsync(req,HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult()){
    if(!resp.IsSuccessStatusCode){Tlog("assist ollama "+(int)resp.StatusCode+" "+sw.ElapsedMilliseconds+"ms");return null;}
    using(var rd=new StreamReader(resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())){
     var sb=new System.Text.StringBuilder();long shown=0;string line;
     while((line=rd.ReadLine())!=null){
      if(line.Trim()=="")continue;bool done=false;
      using(var d=JsonDocument.Parse(line)){if(d.RootElement.TryGetProperty("message",out var m)&&m.TryGetProperty("content",out var ct))sb.Append(ct.GetString());done=d.RootElement.TryGetProperty("done",out var dn)&&dn.GetBoolean();}
      if(first<0&&sb.Length>0)first=sw.ElapsedMilliseconds;
      if(Cancelled())return null;
      if(done)break;
      if(sb.Length>0&&sw.ElapsedMilliseconds-shown>400){shown=sw.ElapsedMilliseconds;partial(sb.ToString());}
     }
     Tlog("assist ollama stream first="+first+"ms total="+sw.ElapsedMilliseconds+"ms");
     return sb.ToString();}}}}
  catch(Exception x){if(x is TaskCanceledException)ollamaTimedOut=true;Tlog("assist ollama stream "+x.GetType().Name+" "+sw.ElapsedMilliseconds+"ms");return null;}
 }
 static string OllamaChat(string[][] msgs,bool json,int max){
  var sw=Stopwatch.StartNew();
  try{using(var c=WebClient(25)){
   var body=new Dictionary<string,object>{{"model",macModel},{"stream",false},{"think",false},{"keep_alive",-1},
    {"messages",msgs.Select(m=>new Dictionary<string,string>{{"role",m[0]},{"content",m[1]}}).ToArray()},{"options",new Dictionary<string,object>{{"num_predict",max},{"temperature",0.5}}}};
   if(json)body["format"]="json";
   var resp=c.PostAsync("http://"+macHost+":11434/api/chat",new StringContent(JsonSerializer.Serialize(body),System.Text.Encoding.UTF8,"application/json")).GetAwaiter().GetResult();
   string js=resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();Tlog("assist ollama "+(int)resp.StatusCode+" "+sw.ElapsedMilliseconds+"ms");
   if(!resp.IsSuccessStatusCode)return null;
   using(var d=JsonDocument.Parse(js))return d.RootElement.GetProperty("message").GetProperty("content").GetString();}}
  catch(Exception x){if(x is TaskCanceledException)ollamaTimedOut=true;Tlog("assist ollama "+x.GetType().Name+" "+sw.ElapsedMilliseconds+"ms");return null;}
 }
 // The answer as text. Home Assistant's own agent goes first: commands it knows ("allume le salon", "quelle heure est-il")
 // run locally, at once and for free. Anything else goes to the Groq agent, whose free tier allows few tokens a minute:
 // follow-ups within 3 minutes keep its conversation, and a request too large for the tier is sent again without it.
 static volatile string runGen="",assistHeardTop="";static volatile bool ollamaTimedOut;
 static bool Cancelled(){return runGen!=assistGen.ToString();}
 static string Converse(string text){
  ollamaTimedOut=false;lastTool=""; // the conversation moved on from the last tool
  string local=AskAgent(text,"conversation.home_assistant","",out string ltype,out _);
  if(ltype!="error"&&local!=""){assistBy="conversation.home_assistant";return local;}
  // "éteins la lampe musique et la lampe orange": Home Assistant's own assistant takes one device at a time,
  // so each part goes to it with the verb; only if one fails does the whole sentence go to the model.
  string fast=FastLights(text);
  if(fast!=null)return fast;
  string split=SplitHomeCommand(text);
  if(split!=null){assistBy="conversation.home_assistant";return split;}
  if((DateTime.UtcNow-assistConvAt).TotalMinutes>3)assistConv="";
  if(macUp&&!askHome.IsMatch(text)){string c=ChatDirect(text);if(c!=null)return c;}
  if(Cancelled())return "";
  if(macUp&&!ollamaTimedOut){assistBy=macAgent;string m=AskAgent(text,macAgent,assistConvBy==macAgent?assistConv:"",out string mtype,out string mconv);
   if(mtype!="error"&&m!=""){assistConv=mconv;assistConvBy=macAgent;assistConvAt=DateTime.UtcNow;return m;}}
  if(Cancelled())return "";
  assistBy="";
  return macUp?"Le Mac n’a pas répondu à temps, réessaie.":"Le Mac est en veille : l’assistant local n’est pas disponible.";
 }
 static string SplitHomeCommand(string text){
  var m=Regex.Match(text.Trim().TrimEnd('.','!'),@"^(?<v>(?:peux-tu |tu peux )?(?:allume[rz]?|[ée]tein[sdt]?(?:re|s)?|[ée]teignez|coupe[rz]?|ouvre[rz]?|ferme[rz]?|baisse[rz]?|monte[rz]?|active[rz]?|d[ée]sactive[rz]?))\s+(?<rest>.+)$",RegexOptions.IgnoreCase);
  if(!m.Success)return null;
  var parts=Regex.Split(m.Groups["rest"].Value,@"\s*(?:,|\bet\b|\bpuis\b)\s*",RegexOptions.IgnoreCase).Select(x=>x.Trim()).Where(x=>x!="").ToList();
  if(parts.Count<2||parts.Count>5)return null;
  var answers=new string[parts.Count];bool ok=true;
  Parallel.For(0,parts.Count,i=>{
   string a=AskAgent(m.Groups["v"].Value+" "+parts[i],"conversation.home_assistant","",out string t,out _);
   if(t=="error"||a=="")ok=false;else answers[i]=a;});
  Tlog("assist split "+parts.Count+" parts ok="+ok);
  if(!ok)return null;
  var distinct=answers.Distinct().ToList();
  return distinct.Count==1&&parts.Count>1?distinct[0]:string.Join(" ",distinct);
 }
 static string SttLabel(){return assistSttBy=="typed"?"texte":assistSttBy==macStt?"Whisper (Mac)":assistSttBy==assistStt?"Groq (Whisper)":"…";}
 static string AgentLabel(string a){if(moreLabels.TryGetValue(a,out var ml))return ml;return a=="conversation.home_assistant"?"Home Assistant (local)":a=="apple tv"?"Apple TV":a=="météo"?"Open-Meteo":a=="bourse"?"Yahoo Finance":a=="transports"?"Paris Mobilités":a==macModel?"Qwen 3.6 35B (Mac)"+(assistWeb?" + web"+(assistWebSources!=""?" ("+assistWebSources+")":""):""):a==macAgent?"Qwen 3.6 35B (Mac, outils maison)":a.Contains("groq")?"Groq":a.Contains("openrouter")?"OpenRouter":a.Contains("google")||a.Contains("gemini")?"Gemini":a;}
 static string AskAgent(string text,string agent,string conv,out string type,out string convOut){
  type="error";convOut="";
  var q=new Dictionary<string,string>{{"text",text},{"language","fr"},{"agent_id",agent}};if(conv!="")q["conversation_id"]=conv;
  var sw=Stopwatch.StartNew();string js=null;LoadHaConfig();
  foreach(var b in haUrls){try{using(var resp=HaClientLong().PostAsync(b+"/api/conversation/process",new StringContent(JsonSerializer.Serialize(q),System.Text.Encoding.UTF8,"application/json")).GetAwaiter().GetResult()){if(resp.IsSuccessStatusCode){js=resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();break;}}}catch(TaskCanceledException){break;}catch{}}
  if(js==null){Tlog("assist "+agent+" no answer "+sw.ElapsedMilliseconds+"ms");return "";}
  using(var d=JsonDocument.Parse(js)){var r=d.RootElement;convOut=Str(r,"conversation_id");var resp=r.GetProperty("response");type=Str(resp,"response_type");
   string speech="";try{speech=resp.GetProperty("speech").GetProperty("plain").GetProperty("speech").GetString()??"";}catch{}
   Tlog("assist "+agent+" "+type+" "+sw.ElapsedMilliseconds+"ms"+(type=="error"?" "+speech:""));return speech;}
 }
// Icons drawn for the banners (white on the coloured tile), written once to the helper's own data folder.
 static readonly Dictionary<string,string> bannerIcons=new Dictionary<string,string>{
  {"info","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><circle cx='32' cy='32' r='26' fill='none' stroke='#fff' stroke-width='5'/><rect x='29' y='27' width='6' height='20' rx='3' fill='#fff'/><circle cx='32' cy='19' r='4' fill='#fff'/></svg>"},
  {"pluie","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><path d='M18 38a11 11 0 0 1 1-22 15 15 0 0 1 28 3 9.5 9.5 0 0 1-1 19z' fill='#fff'/><g stroke='#fff' stroke-width='4' stroke-linecap='round'><path d='M22 45l-3 8'/><path d='M33 45l-3 8'/><path d='M44 45l-3 8'/></g></svg>"},
  {"felix","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><circle cx='32' cy='32' r='26' fill='none' stroke='#fff' stroke-width='5'/><circle cx='32' cy='22' r='7' fill='#fff'/><path d='M14 38h36' stroke='#fff' stroke-width='4' stroke-linecap='round'/></svg>"},
  {"plex","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><path d='M22 10h14l16 22-16 22H22l16-22z' fill='#fff'/></svg>"},
  {"maison","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><path d='M10 30L32 11l22 19' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'/><path d='M17 27v25h30V27' fill='none' stroke='#fff' stroke-width='5' stroke-linejoin='round'/><rect x='27' y='37' width='10' height='15' fill='#fff'/></svg>"},
  {"velo","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><g fill='none' stroke='#fff' stroke-width='4' stroke-linecap='round' stroke-linejoin='round'><circle cx='16' cy='42' r='10'/><circle cx='48' cy='42' r='10'/><path d='M16 42l10-18h16l6 18M26 24l8 18h-18M38 16h8'/></g></svg>"},
  {"metro","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><circle cx='32' cy='32' r='26' fill='none' stroke='#fff' stroke-width='5'/><path d='M20 44V20l12 16 12-16v24' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'/></svg>"},
  {"bourse","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><path d='M8 46l16-16 10 10 20-22' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'/><path d='M42 18h12v12' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'/></svg>"},
  {"micro","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='23' y='8' width='18' height='32' rx='9' fill='#fff'/><path d='M14 30a18 18 0 0 0 36 0M32 48v9M22 57h20' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round'/></svg>"},
  {"soleil","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><circle cx='32' cy='32' r='12' fill='white'/><g stroke='white' stroke-width='5' stroke-linecap='round'><path d='M32 6v8M32 50v8M6 32h8M50 32h8M13.6 13.6l5.7 5.7M44.7 44.7l5.7 5.7M13.6 50.4l5.7-5.7M44.7 19.3l5.7-5.7'/></g></svg>"},
  {"nuage","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><path d='M18 48a12 12 0 0 1-1-24 16 16 0 0 1 30.5 4A10 10 0 0 1 46 48z' fill='white'/></svg>"},
  {"neige","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><g stroke='white' stroke-width='5' stroke-linecap='round'><path d='M32 8v48M11 20l42 24M11 44l42-24'/></g></svg>"},
  {"alerte","<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><path d='M32 8l26 46H6z' fill='none' stroke='#fff' stroke-width='5' stroke-linejoin='round'/><rect x='29' y='24' width='6' height='16' rx='3' fill='#fff'/><circle cx='32' cy='47' r='3.5' fill='#fff'/></svg>"},
 };
 static readonly Dictionary<string,string> iconTint=new Dictionary<string,string>{{"info","#5B7CFA"},{"pluie","#2F80ED"},{"felix","#27AE60"},{"plex","#E5A00D"},{"maison","#8E5CF7"},{"velo","#16A085"},{"alerte","#E74C3C"},{"metro","#C9A227"},{"bourse","#2D9CDB"}};
 // "icon name" → drawn icon; "camera.x" / "image.x" / any entity with a picture → that picture through Home Assistant.
 static string BannerPicture(string what){
  try{
   if(string.IsNullOrEmpty(what))return "";
   if(bannerIcons.TryGetValue(what,out var svg)){string f=System.IO.Path.Combine(SharedDir("icons"),what+".svg");if(!File.Exists(f))File.WriteAllText(f,svg);return f;}
   if(what.StartsWith("/")&&File.Exists(what))return what;
   if(Regex.IsMatch(what,@"^[a-z_]+\.[a-z0-9_]+$")){
    string json=HaGet("/api/states/"+what);if(json==null)return "";
    using(var doc=JsonDocument.Parse(json)){string picture=Str(doc.RootElement.GetProperty("attributes"),"entity_picture");if(picture.StartsWith("/api/"))return HaImage(picture,"banner",Hash(picture+DateTime.UtcNow.Ticks));}
   }
  }catch{}
  return "";
 }
 static string Tint(string icon){return iconTint.TryGetValue(icon??"",out var c)?c:"#5B7CFA";}

 // ---- alerts as banners, over Home, apps or the Apple TV ----
 // Home Assistant pushes them over one long-lived WebSocket: the "belair_notify" event (script « BelAir OS · Message à la TV »)
 // and Félix's state changes arrive at once; rain is checked every 15 minutes.
 Tizen.NUI.Timer watchTimer,pumpTimer;bool watchHeld;static bool pushStarted;
 static readonly System.Collections.Concurrent.ConcurrentQueue<string[]> pendingAlerts=new System.Collections.Concurrent.ConcurrentQueue<string[]>();
 static int checking;static bool rainAlerted;static DateTime lastRainCheck=DateTime.MinValue;
 void StartWatch(){
  if(watchTimer!=null)return;
  if(!watchHeld){watchHeld=true;System.Threading.Interlocked.Increment(ref haBusy);}KeepWarm();
  watchTimer=new Tizen.NUI.Timer(300000);watchTimer.Tick+=(o,e)=>{RunCheck();return true;};watchTimer.Start();
  pumpTimer=new Tizen.NUI.Timer(500);pumpTimer.Tick+=(o,e)=>{if(closeRequested){closeRequested=false;bannerQueue.Clear();if(banner!=null)CloseBanner();}while(pendingAlerts.TryDequeue(out var a)){long at;if(a.Length>4&&long.TryParse(a[4],out at)&&(DateTime.UtcNow-new DateTime(at,DateTimeKind.Utc)).TotalHours>3){Tlog("alert dropped (old) "+a[0]);continue;}ShowBanner(a[0],a[1],Tint(a[2]),a[2],a.Length>3?a[3]:"0");}while(pendingNotices.TryDequeue(out var n))toastQueue.Enqueue(n);if(pendingAsk.TryDequeue(out var ask))AskText(ask);while(pendingRemap.TryDequeue(out var rm))RunRemap(rm);while(pendingShot.TryDequeue(out var sr))try{StartShot(sr);}catch(Exception sx){shotBusy=false;Tlog("shot "+sx.GetType().Name);}try{CheckTimers();}catch(Exception tx){Tlog("timers "+tx.GetType().Name);}NextToast();return true;};pumpTimer.Start();
  RunCheck();StartPush();Task.Run(()=>RcInit());Tlog("watch on");
 }
 void StopWatch(){
  watchTimer?.Stop();watchTimer=null;pumpTimer?.Stop();pumpTimer=null;
  if(watchHeld){watchHeld=false;haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}
  Tlog("watch off");
 }
 static void StartPush(){
  if(pushStarted)return;pushStarted=true;
  var th=new System.Threading.Thread(()=>{
   while(true){
    try{
     WithHaSocket<string>((ws,ct)=>{
      WsSend(ws,"{\"id\":1,\"type\":\"subscribe_events\",\"event_type\":\"belair_notify\"}",ct);
      WsSend(ws,"{\"id\":3,\"type\":\"subscribe_events\",\"event_type\":\"belair_close\"}",ct);
      WsSend(ws,"{\"id\":5,\"type\":\"subscribe_events\",\"event_type\":\"belair_ask\"}",ct);
      WsSend(ws,"{\"id\":6,\"type\":\"subscribe_events\",\"event_type\":\"belair_shot\"}",ct);
      WsSend(ws,"{\"id\":4,\"type\":\"subscribe_trigger\",\"trigger\":{\"platform\":\"state\",\"entity_id\":\"media_player.appletv_appletv\"}}",ct);
      WsSend(ws,"{\"id\":2,\"type\":\"subscribe_trigger\",\"trigger\":{\"platform\":\"state\",\"entity_id\":\"vacuum.felix\"}}",ct);
      Tlog("push connected");
      while(ws.State==System.Net.WebSockets.WebSocketState.Open){
       string msg=WsRecv(ws,ct);if(msg==null)break;
       try{using(var doc=JsonDocument.Parse(msg)){
        var r=doc.RootElement;if(Str(r,"type")!="event")continue;var ev=r.GetProperty("event");
        int sid=r.GetProperty("id").GetInt32();
        if(sid==3){closeRequested=true;Tlog("close requested");continue;}
        if(sid==6){QueueShot(ev.GetProperty("data"));Tlog("shot request");continue;}
        if(sid==5){string t=Str(ev.GetProperty("data"),"text");if(t!=""){pendingAsk.Enqueue(t);Tlog("ask "+t);}continue;}
        // The Apple TV remote's centre click toggles play/pause: with a banner up, take it as "close" and put playback back as it was.
        if(sid==4){if(!bannerVisible||DateTime.UtcNow<ignoreAtvUntil)continue;var tr=ev.GetProperty("variables").GetProperty("trigger");string f=Str(tr.GetProperty("from_state"),"state"),t=Str(tr.GetProperty("to_state"),"state");
         if(f=="playing"&&t=="paused"||f=="paused"&&t=="playing"){bannerVisible=false;ignoreAtvUntil=DateTime.UtcNow.AddSeconds(5);closeRequested=true;Tlog("close by Apple TV click "+f+">"+t);string want=f;
          // Plex ignores a command that lands while it is still handling the click: wait, then check once more.
          Task.Run(()=>{for(int attempt=0;attempt<2;attempt++){System.Threading.Thread.Sleep(attempt==0?1300:2200);
           string now="";try{string js=HaGet("/api/states/media_player.appletv_appletv");if(js!=null)using(var d2=JsonDocument.Parse(js))now=Str(d2.RootElement,"state");}catch{}
           if(now==want)break;ignoreAtvUntil=DateTime.UtcNow.AddSeconds(5);
           HaPost("/api/services/media_player/"+(want=="playing"?"media_play":"media_pause"),"{\"entity_id\":\"media_player.appletv_appletv\"}");Tlog("restore "+want+" (was "+now+")");}});}
         continue;}
        if(sid==1){var d=ev.GetProperty("data");string img=Str(d,"image");string to=d.TryGetProperty("timeout",out var tv)?tv.ToString():"0";
         string ttl=Str(d,"title")!=""?Str(d,"title"):"Maison";
         // "discret": true → the small card that closes by itself (timeout in seconds, 8 by default)
         if(d.TryGetProperty("discret",out var dv)&&dv.ValueKind==JsonValueKind.True){int ds;Notice(ttl,Str(d,"message"),img!=""&&!img.Contains('.')?img:"maison",int.TryParse(to,out ds)&&ds>0?ds:8);}
         else Alert(ttl,Str(d,"message"),img!=""?img:"maison",to);}
        else{var trig=ev.GetProperty("variables").GetProperty("trigger");string from=Str(trig.GetProperty("from_state"),"state"),now=Str(trig.GetProperty("to_state"),"state");
         if(from=="cleaning"&&(now=="returning"||now=="docked"))Notice("Félix a terminé","Le ménage est fini, il rentre à sa base.","felix",10);
         else if(now=="error"&&from!="error")Notice("Félix est bloqué","Il a besoin d’aide : voir la page Félix ou l’appli Roborock.","alerte",20);}
       }}catch{}
      }
      return null;
     },86400);
    }catch{}
    Tlog("push reconnect");System.Threading.Thread.Sleep(15000);
   }
  }){IsBackground=true};
  th.Start();
 }
 static void RunCheck(){
  if(System.Threading.Interlocked.Exchange(ref checking,1)==1)return;
  Task.Run(()=>{try{if(TvOff()){Tlog("checks skipped: TV off");return;}try{CheckRain();}catch{}try{CheckMetro();}catch{}try{CheckMarkets();}catch{}}finally{System.Threading.Interlocked.Exchange(ref checking,0);}});
 }
 static bool TvOff(){
  try{string js=HaGet("/api/states/media_player.salon_tv_2");if(js==null)return false;
   using(var d=JsonDocument.Parse(js)){string st=Str(d.RootElement,"state");return st=="off"||st=="standby";}}
  catch{return false;}
 }
 // Alerts come from background threads: a Home Assistant picture is fetched here, so showing the banner on the main
 // thread (which also answers the Home key) never waits on the network.
 static void Alert(string title,string body,string icon,string timeout="0"){
  if(Regex.IsMatch(icon??"",@"^[a-z_]+\.[a-z0-9_]+$")){string pic=BannerPicture(icon);icon=pic!=""?pic:"info";}
  pendingAlerts.Enqueue(new[]{title,body,icon,timeout,DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)});Tlog("alert "+title);
 }
 // Rain within the hour (15-minute steps, see FetchRain), once per shower.
 static void CheckRain(){
  if((DateTime.UtcNow-lastRainCheck).TotalMinutes<15)return;
  lastRainCheck=DateTime.UtcNow;var rain=FetchRain();
  if(rain==null||rain.Count<5)return;
  if(rain.All(r=>r.Item2<0.1)){rainAlerted=false;return;}
  if(!rainAlerted&&rain[0].Item2<0.1){int i=rain.FindIndex(r=>r.Item2>=0.2);if(i>0&&i<=4){rainAlerted=true;double total=rain.Skip(i).Take(4).Sum(r=>r.Item2);
   Notice("Pluie vers "+rain[i].Item1,"Environ "+total.ToString("0.0",CultureInfo.GetCultureInfo("fr-FR"))+" mm attendus dans l’heure. Pensez au parapluie.","pluie",12);}}
 }
 // Line 6 disrupted, in the morning only (6 h – 10 h): once per disruption and per day.
 static string metroAlerted="";static DateTime lastMetroCheck=DateTime.MinValue;
 static void CheckMetro(){
  var now=DateTime.Now;if(now.Hour<6||now.Hour>=10)return;
  if((DateTime.UtcNow-lastMetroCheck).TotalMinutes<10)return;
  lastMetroCheck=DateTime.UtcNow;var t=ParseTraffic(FetchAlertsJson());if(!t.HasAlert)return;
  string key=now.ToString("yyyyMMdd")+t.Header;lock(marketAlerted){LoadAlerted();if(key==metroAlerted||marketAlerted.Contains("metro:"+key))return;metroAlerted=key;marketAlerted.Add("metro:"+key);SaveAlerted();}
  Notice("Ligne 6 · "+(t.Header!=""?t.Header:"perturbée"),t.Description!=""?t.Description:t.Effect,"metro",15);
 }
 // A quote of the Bourse tab moving 3 % or more since the previous close, while its market is open: once per day and direction.
 static readonly HashSet<string> marketAlerted=new HashSet<string>();static DateTime lastMarketCheck=DateTime.MinValue;
 // A film or a series on the Apple TV (playing or paused): stock alerts wait until it is over; a move that still
 // stands then is shown at the next check.
 static bool WatchingFilm(){
  try{string js=HaGet("/api/states/"+atvEntity);if(js==null)return false;
   using(var d=JsonDocument.Parse(js)){var r=d.RootElement;string st=Str(r,"state");if(st!="playing"&&st!="paused")return false;
    var a=r.GetProperty("attributes");string type=Str(a,"media_content_type"),app=Str(a,"app_name");
    if(type=="movie"||type=="tvshow"||type=="episode"||type=="video")return true;
    return Regex.IsMatch(app,@"^(Netflix|Plex|Prime Video|Disney\+|CANAL\+|TV|Molotov|france•tv|6play|ARTE|Hulu|Free TV|Infuse|VLC|Apple TV)",RegexOptions.IgnoreCase);}}
  catch{return false;}
 }
 static bool alertedLoaded;
 static string AlertedFile(){return System.IO.Path.Combine(SharedDir("config"),"alerted.txt");}
 static void LoadAlerted(){
  if(alertedLoaded)return;alertedLoaded=true;
  try{if(File.Exists(AlertedFile()))foreach(var l in File.ReadAllLines(AlertedFile()))if(l.Trim()!="")marketAlerted.Add(l.Trim());}catch{}
 }
 static void SaveAlerted(){
  // today's and yesterday's only
  string today=DateTime.Now.ToString("yyyyMMdd"),yday=DateTime.Now.AddDays(-1).ToString("yyyyMMdd");
  try{File.WriteAllLines(AlertedFile(),marketAlerted.Where(k=>k.Contains(today)||k.Contains(yday)));}catch{}
 }
 static void CheckMarkets(){
  var now=DateTime.Now;if(now.DayOfWeek==DayOfWeek.Saturday||now.DayOfWeek==DayOfWeek.Sunday||now.Hour<9||now.Hour>=23)return;
  if((DateTime.UtcNow-lastMarketCheck).TotalMinutes<15)return;
  if(WatchingFilm()){Tlog("markets: held during a film");return;}
  lastMarketCheck=DateTime.UtcNow;
  var list=MarketAge()<600?CachedMarkets():FetchMarkets();if(list==null)return;
  long unix=DateTimeOffset.UtcNow.ToUnixTimeSeconds();var fr=CultureInfo.GetCultureInfo("fr-FR");var hits=new List<string[]>();
  foreach(var q in list){
   if(q.Previous<=0||q.Symbol=="EURUSD=X"||unix-q.Time>1800)continue; // a closed market still shows its last session's move
   double pct=(q.Price-q.Previous)/q.Previous*100;if(Math.Abs(pct)<3)continue;
   string key=DateTimeOffset.FromUnixTimeSeconds(q.Time).ToString("yyyyMMdd")+q.Symbol+(pct>0?"+":"-");
   lock(marketAlerted){LoadAlerted();if(!marketAlerted.Add(key))continue;SaveAlerted();}
   string cur=q.Currency=="USD"?" $":q.Currency=="EUR"?" €":"",fmt=q.Price>=1000?"N0":"N2";
   hits.Add(new[]{q.Name+" "+(pct>0?"+":"−")+Math.Abs(pct).ToString("0.0",fr)+" %","Cours "+q.Price.ToString(fmt,fr)+cur+" · clôture veille "+q.Previous.ToString(fmt,fr)+cur});
  }
  // several at once (often at the US opening): one card that lists them
  if(hits.Count==1)Notice(hits[0][0],hits[0][1],"bourse",12);
  else if(hits.Count>1)Notice("Bourse · "+hits.Count+" fortes variations",string.Join(" · ",hits.Select(h=>h[0])),"bourse",15);
 }
 // ---- rain in the next two hours, 15-minute steps (same place as the forecast) ----
 static HttpClient webClient;
 static string WebGet(string url){
  if(webClient==null){var c=new HttpClient{Timeout=TimeSpan.FromSeconds(12)};c.DefaultRequestHeaders.Add("User-Agent","BelAirOS-TV/1.0");webClient=c;}
  try{return webClient.GetStringAsync(url).GetAwaiter().GetResult();}catch{return null;}
 }
 // Rain by quarter of an hour, the first step being the current one. Météo-France's minute-by-minute nowcast (through
 // Home Assistant) decides the coming hour when it is there; Open-Meteo gives the rest and is the fallback.
 static List<Tuple<string,double>> FetchRain(){
  var om=FetchRainOpenMeteo();var mf=FetchRainMeteoFrance();
  if(mf==null||mf.Count==0)return om?.Select(r=>Tuple.Create(r.Item1.ToString("HH:mm",CultureInfo.InvariantCulture),r.Item2)).ToList();
  var slots=om;
  if(slots==null){var q=DateTime.Now;q=new DateTime(q.Year,q.Month,q.Day,q.Hour,q.Minute/15*15,0);slots=Enumerable.Range(0,5).Select(i=>Tuple.Create(q.AddMinutes(15*i),0.0)).ToList();}
  DateTime last=mf.Max(x=>x.Item1);
  var list=new List<Tuple<string,double>>();
  foreach(var sl in slots){
   double v=sl.Item2;
   if(sl.Item1<=last){var inSlot=mf.Where(x=>x.Item1>=sl.Item1&&x.Item1<sl.Item1.AddMinutes(15)).ToList();
    if(inSlot.Count>0)v=inSlot.Max(x=>x.Item2);else if(sl.Item1.AddMinutes(15)>mf.Min(x=>x.Item1))v=mf.Where(x=>x.Item1<=sl.Item1).Select(x=>x.Item2).DefaultIfEmpty(v).Last();}
   list.Add(Tuple.Create(sl.Item1.ToString("HH:mm",CultureInfo.InvariantCulture),v));
  }
  return list;
 }
 static List<Tuple<DateTime,double>> FetchRainOpenMeteo(){
  string json=WebGet("https://api.open-meteo.com/v1/forecast?latitude=48.8566&longitude=2.3522&minutely_15=precipitation&forecast_minutely_15=9&timezone=Europe%2FParis");
  if(json==null)return null;
  try{using(var doc=JsonDocument.Parse(json)){
   var m=doc.RootElement.GetProperty("minutely_15");var times=m.GetProperty("time");var mm=m.GetProperty("precipitation");
   var list=new List<Tuple<DateTime,double>>();
   for(int i=0;i<times.GetArrayLength();i++){DateTime t;if(!DateTime.TryParse(times[i].GetString(),CultureInfo.InvariantCulture,DateTimeStyles.None,out t))continue;
    list.Add(Tuple.Create(t,mm[i].ValueKind==JsonValueKind.Number?mm[i].GetDouble():0));}
   return list.Count>0?list:null;
  }}catch{return null;}
 }
 // Météo-France's "next rain" sensor: a level in words for 0 to 55 minutes ahead, read as millimetres per quarter of an hour.
 static string mfRainEntity;static DateTime mfRainLookup=DateTime.MinValue;
 static List<Tuple<DateTime,double>> FetchRainMeteoFrance(){
  try{
   if(mfRainEntity==null){
    if((DateTime.UtcNow-mfRainLookup).TotalMinutes<30)return null;mfRainLookup=DateTime.UtcNow;
    var all=HaAllStates();if(all==null)return null;
    using(var doc=all)foreach(var e in doc.RootElement.EnumerateArray()){string id=Str(e,"entity_id");
     if(id.StartsWith("sensor.")&&e.TryGetProperty("attributes",out var at)&&at.TryGetProperty("1_hour_forecast",out _)){mfRainEntity=id;break;}}
    Tlog("meteo-france rain "+(mfRainEntity??"none"));if(mfRainEntity==null)return null;
   }
   string json=HaGet("/api/states/"+mfRainEntity);if(json==null)return null;
   using(var doc=JsonDocument.Parse(json)){
    var a=doc.RootElement.GetProperty("attributes");DateTimeOffset reference;
    if(!DateTimeOffset.TryParse(Str(a,"forecast_time_ref"),CultureInfo.InvariantCulture,DateTimeStyles.None,out reference))return null;
    if((DateTimeOffset.UtcNow-reference).TotalMinutes>40)return null;
    var list=new List<Tuple<DateTime,double>>();
    foreach(var p in a.GetProperty("1_hour_forecast").EnumerateObject()){
     var m=Regex.Match(p.Name,@"^(\d+) ?min");if(!m.Success||p.Value.ValueKind!=JsonValueKind.String)continue;
     string t=(p.Value.GetString()??"").ToLowerInvariant();
     double v=t.Contains("sec")?0:t.Contains("faible")?0.3:t.Contains("modér")?1.0:t.Contains("forte")?2.5:t.Contains("pluie")||t.Contains("neige")?0.5:-1;
     if(v<0)continue;
     list.Add(Tuple.Create(reference.AddMinutes(int.Parse(m.Groups[1].Value)).LocalDateTime,v));
    }
    return list.Count>=5?list:null;
   }
  }catch(Exception x){Tlog("meteo-france rain "+x.GetType().Name);return null;}
 }
 static string FetchRainJson(){
  var rain=FetchRain();if(rain==null)return null;
  return JsonSerializer.Serialize(rain.Select(r=>new object[]{r.Item1,Math.Round(r.Item2,2)}).ToList());
 }
 // ---- Vélib' stations and Lime bikes around Bel-Air (public GBFS feeds, no account) ----
 const double belAirLat=48.8566,belAirLon=2.3522;
 static List<string[]> velibNear;static DateTime velibInfoAt=DateTime.MinValue;
 // The plan is centred on home: Home Assistant's zone.home (never stored in the code); Bel-Air metro until it is read.
 static double ctrLat=belAirLat,ctrLon=belAirLon;static bool ctrLoaded;
 // Demo mode for screenshots (/tmp/quiet-demo): plans centred on the Élysée palace, fictional devices on Localiser.
 static bool Demo(){try{return File.Exists("/tmp/quiet-demo");}catch{return false;}}static bool demoCenter;
 static void LoadCenter(){
  bool demo=Demo();
  if(demo!=demoCenter){demoCenter=demo;velibNear=null;ctrLoaded=false;Tlog("centre "+(demo?"demo":"home"));if(demo){ctrLat=48.87042;ctrLon=2.31674;ctrLoaded=true;return;}}
  if(ctrLoaded)return;
  try{string json=HaGet("/api/states/zone.home");if(json==null)return;using(var doc=JsonDocument.Parse(json)){var a=doc.RootElement.GetProperty("attributes");
   if(a.TryGetProperty("latitude",out var la)&&la.ValueKind==JsonValueKind.Number&&a.TryGetProperty("longitude",out var lo)&&lo.ValueKind==JsonValueKind.Number){ctrLat=la.GetDouble();ctrLon=lo.GetDouble();ctrLoaded=true;velibNear=null;}}}catch{}
 }
 static double Dx(double lon){return (lon-ctrLon)*111320*Math.Cos(ctrLat*Math.PI/180);}
 static double Dy(double lat){return (lat-ctrLat)*111320;}
 static double Meters(double lat,double lon){double dx=Dx(lon),dy=Dy(lat);return Math.Sqrt(dx*dx+dy*dy);}
 static string FetchMobilityJson(){
  LoadCenter();
  const string velib="https://velib-metropole-opendata.smovengo.cloud/opendata/Velib_Metropole/";
  if(velibNear==null||(DateTime.UtcNow-velibInfoAt).TotalHours>=24){
   string info=WebGet(velib+"station_information.json");
   if(info!=null)try{using(var doc=JsonDocument.Parse(info)){
    var list=new List<Tuple<double,string,string>>();
    foreach(var st in doc.RootElement.GetProperty("data").GetProperty("stations").EnumerateArray()){double la=st.GetProperty("lat").GetDouble(),lo=st.GetProperty("lon").GetDouble(),d=Meters(la,lo);if(d<700)list.Add(Tuple.Create(d,st.GetProperty("station_id").ToString(),Str(st,"name")+"|"+(int)Math.Round(Dx(lo))+"|"+(int)Math.Round(Dy(la))));}
    velibNear=list.OrderBy(x=>x.Item1).Take(4).Select(x=>{var q=x.Item3.Split('|');return new[]{x.Item2,q[0],((int)x.Item1).ToString(),q[1],q[2]};}).ToList();velibInfoAt=DateTime.UtcNow;
   }}catch{}
  }
  var ms=new MemoryStream();
  using(var w=new Utf8JsonWriter(ms)){
   w.WriteStartObject();w.WriteStartArray("Velib");
   string status=velibNear!=null&&velibNear.Count>0?WebGet(velib+"station_status.json"):null;
   if(status!=null)try{using(var doc=JsonDocument.Parse(status)){
    var byId=new Dictionary<string,JsonElement>();foreach(var st in doc.RootElement.GetProperty("data").GetProperty("stations").EnumerateArray())byId[st.GetProperty("station_id").ToString()]=st.Clone();
    foreach(var n in velibNear){if(!byId.TryGetValue(n[0],out var st))continue;int mech=0,ebike=0;
     if(st.TryGetProperty("num_bikes_available_types",out var types))foreach(var t in types.EnumerateArray()){if(t.TryGetProperty("mechanical",out var m)&&m.ValueKind==JsonValueKind.Number)mech+=m.GetInt32();if(t.TryGetProperty("ebike",out var eb)&&eb.ValueKind==JsonValueKind.Number)ebike+=eb.GetInt32();}
     bool open=!st.TryGetProperty("is_renting",out var rent)||rent.ValueKind!=JsonValueKind.Number||rent.GetInt32()==1;
     w.WriteStartObject();w.WriteString("Name",n[1]);w.WriteNumber("Dist",int.Parse(n[2]));w.WriteNumber("Mech",mech);w.WriteNumber("Ebike",ebike);w.WriteNumber("Docks",st.TryGetProperty("num_docks_available",out var dk)&&dk.ValueKind==JsonValueKind.Number?dk.GetInt32():0);w.WriteBoolean("Open",open);w.WriteNumber("Dx",int.Parse(n[3]));w.WriteNumber("Dy",int.Parse(n[4]));w.WriteEndObject();}
   }}catch{}
   w.WriteEndArray();
   string lime=WebGet("https://data.lime.bike/api/partners/v2/gbfs/paris/free_bike_status");
   int count=0;double nearest=-1;var pts=new List<int[]>();
   if(lime!=null)try{using(var doc=JsonDocument.Parse(lime))foreach(var b in doc.RootElement.GetProperty("data").GetProperty("bikes").EnumerateArray()){
    if(b.TryGetProperty("is_disabled",out var dis)&&dis.ValueKind==JsonValueKind.True||b.TryGetProperty("is_reserved",out var res)&&res.ValueKind==JsonValueKind.True)continue;
    double la=b.GetProperty("lat").GetDouble(),lo=b.GetProperty("lon").GetDouble(),d=Meters(la,lo);if(d<=400){count++;if(nearest<0||d<nearest)nearest=d;if(pts.Count<120){string vt=Str(b,"vehicle_type");int range=b.TryGetProperty("current_range_meters",out var cr)&&cr.ValueKind==JsonValueKind.Number?(int)cr.GetDouble():-1;pts.Add(new[]{(int)Math.Round(Dx(lo)),(int)Math.Round(Dy(la)),range,vt=="e-bike"?0:vt=="scooter"?1:2});}}
   }}catch{count=-1;}
   w.WriteStartObject("Lime");w.WriteNumber("Count",lime==null?-1:count);w.WriteNumber("Near",(int)Math.Round(nearest));w.WriteStartArray("Pts");foreach(var q in pts){w.WriteStartArray();foreach(var v in q)w.WriteNumberValue(v);w.WriteEndArray();}w.WriteEndArray();w.WriteEndObject();
   w.WriteString("At",DateTime.Now.ToString("HH:mm"));w.WriteNumber("MetroDx",(int)Math.Round(Dx(belAirLon)));w.WriteNumber("MetroDy",(int)Math.Round(Dy(belAirLat)));w.WriteBoolean("Home",ctrLoaded);
   w.WriteEndObject();
  }
  return System.Text.Encoding.UTF8.GetString(ms.ToArray());
 }
 // ---- Localiser: every tracked device with a position (iCloud, companion app), relative to home ----
 const string findTemplate="{% set ns=namespace(o=[]) %}{% for s in states.device_tracker if s.attributes.latitude is defined and s.attributes.longitude is defined %}{% set d=device_id(s.entity_id) %}{% set ents=device_entities(d) if d else [] %}{% set snd=ents|select('search','play_sound')|first|default('') %}{% set loc=ents|select('search','last_located')|first|default('') %}{% set ns.o=ns.o+[{'id':s.entity_id,'name':s.name,'lat':s.attributes.latitude,'lon':s.attributes.longitude,'bat':s.attributes.battery|default(-1),'bs':s.attributes.battery_status|default(''),'model':s.attributes.device_name|default(''),'state':s.state,'zone':(state_attr('zone.'~s.state,'friendly_name') or ''),'acc':s.attributes.gps_accuracy|default(0),'sound':snd,'located':(states(loc) if loc else s.last_updated|string)}] %}{% endfor %}{{ ns.o|tojson }}";
 static readonly System.Collections.Concurrent.ConcurrentDictionary<string,double[]> findPos=new System.Collections.Concurrent.ConcurrentDictionary<string,double[]>();
 // Rounded temperature without the "-0" that .NET prints for values just below zero.
 static double R0(double v){var r=Math.Round(v);return r==0?0:r;}
 // Web Mercator "world" coordinates (0..256 at zoom 0): exact positions at any scale, from the street to the whole world.
 static double[] Merc(double lat,double lon){double r=lat*Math.PI/180;return new[]{(lon+180)/360*256,(1-Math.Log(Math.Tan(r)+1/Math.Cos(r))/Math.PI)/2*256};}
 static string FetchFindJson(){
  LoadCenter();
  if(Demo()){
   var now=DateTime.UtcNow;string Iso(int min)=>now.AddMinutes(-min).ToString("yyyy-MM-ddTHH:mm:ss+00:00");
   var demo=new[]{new{n="iPhone",m="iPhone 17 Pro",st="home",b=82,bs="NotCharging",dx=8,dy=-5,acc=12,t=1},new{n="MacBook Air",m="MacBook Air (13-inch, M5)",st="home",b=64,bs="Charging",dx=-14,dy=9,acc=35,t=4},
    new{n="AirPods Pro",m="AirPods Pro (2nd generation)",st="not_home",b=-1,bs="",dx=430,dy=-260,acc=18,t=9},new{n="iPhone (famille)",m="iPhone 17",st="not_home",b=41,bs="NotCharging",dx=-820,dy=610,acc=9,t=2},new{n="iPad",m="iPad Air",st="not_home",b=17,bs="NotCharging",dx=1900,dy=-1300,acc=25,t=26}};
   var dms=new MemoryStream();using(var w=new Utf8JsonWriter(dms)){var hm=Merc(ctrLat,ctrLon);w.WriteStartObject();w.WriteStartArray("home");w.WriteNumberValue(hm[0]);w.WriteNumberValue(hm[1]);w.WriteEndArray();w.WriteStartArray("items");int i=0;foreach(var d in demo){i++;double dla=ctrLat+d.dy/111320.0,dlo=ctrLon+d.dx/(111320.0*Math.Cos(ctrLat*Math.PI/180));var dm=Merc(dla,dlo);w.WriteStartObject();w.WriteNumber("wx",dm[0]);w.WriteNumber("wy",dm[1]);w.WriteString("id","device_tracker.demo_"+i);w.WriteString("name",d.n);w.WriteString("bs",d.bs);w.WriteString("model",d.m);w.WriteString("state",d.st);w.WriteString("zone","");w.WriteString("sound","button.demo_play_sound");w.WriteString("located",Iso(d.t));w.WriteNumber("bat",d.b);w.WriteNumber("acc",d.acc);w.WriteNumber("dist",(long)Math.Sqrt(d.dx*d.dx+d.dy*d.dy));w.WriteNumber("dx",d.dx);w.WriteNumber("dy",d.dy);w.WriteEndObject();
    findPos["device_tracker.demo_"+i]=new[]{dla,dlo};}w.WriteEndArray();w.WriteEndObject();}
   return System.Text.Encoding.UTF8.GetString(dms.ToArray());
  }
  string raw=HaPostJson("/api/template",JsonSerializer.Serialize(new{template=findTemplate}));if(raw==null)return null;
  var ms=new MemoryStream();
  try{using(var doc=JsonDocument.Parse(raw))using(var w=new Utf8JsonWriter(ms)){
   var hm=Merc(ctrLat,ctrLon);w.WriteStartObject();w.WriteStartArray("home");w.WriteNumberValue(hm[0]);w.WriteNumberValue(hm[1]);w.WriteEndArray();
   w.WriteStartArray("items");
   foreach(var d in doc.RootElement.EnumerateArray()){
    double la=d.GetProperty("lat").GetDouble(),lo=d.GetProperty("lon").GetDouble();double dx=Dx(lo),dy=Dy(la);findPos[Str(d,"id")]=new[]{la,lo};
    w.WriteStartObject();var wm=Merc(la,lo);w.WriteNumber("wx",wm[0]);w.WriteNumber("wy",wm[1]);
    foreach(var k in new[]{"id","name","bs","model","state","zone","sound","located"})w.WriteString(k,Str(d,k));
    w.WriteNumber("bat",d.TryGetProperty("bat",out var b)&&b.ValueKind==JsonValueKind.Number?b.GetInt32():-1);
    w.WriteNumber("acc",d.TryGetProperty("acc",out var a)&&a.ValueKind==JsonValueKind.Number?(int)a.GetDouble():0);
    // far away (another city or country): the exact offset is not needed, only the distance
    double dist=Math.Sqrt(dx*dx+dy*dy);
    w.WriteNumber("dist",(long)Math.Round(dist));w.WriteNumber("dx",dist<20000?(int)Math.Round(dx):0);w.WriteNumber("dy",dist<20000?(int)Math.Round(dy):0);
    w.WriteEndObject();
   }
   w.WriteEndArray();w.WriteEndObject();
  }}catch{return null;}
  return System.Text.Encoding.UTF8.GetString(ms.ToArray());
 }
 // ---- street map behind the plans: IGN's Plan IGN (open licence, no key; clean, Apple Plans-like), OpenStreetMap
 // when a tile is missing. Fetched once and kept (a few dozen tiles per view). ----
 // request "dark|width|height|radius": the plan is width×height display pixels, 400 m = radius pixels, centred on Bel-Air.
 static int basemapCalls;
 static readonly System.Threading.SemaphoreSlim tileGate=new System.Threading.SemaphoreSlim(12);
 // One map tile from the cache, else Plan IGN, else OpenStreetMap (IGN has no detailed tiles outside France).
 static string GetTile(string dir,int z,int x,int y){
  string f=System.IO.Path.Combine(dir,z+"_"+x+"_"+y+".png");if(File.Exists(f))return f;
  if(webClient==null)WebGet("about:blank");
  tileGate.Wait();
  try{foreach(var url in new[]{"https://data.geopf.fr/wmts?SERVICE=WMTS&REQUEST=GetTile&VERSION=1.0.0&LAYER=GEOGRAPHICALGRIDSYSTEMS.PLANIGNV2&STYLE=normal&TILEMATRIXSET=PM&TILEMATRIX="+z+"&TILEROW="+y+"&TILECOL="+x+"&FORMAT=image/png","https://tile.openstreetmap.org/"+z+"/"+x+"/"+y+".png"}){
   if(File.Exists(f))break;
   try{var bytes=webClient.GetByteArrayAsync(url).GetAwaiter().GetResult();if(bytes.Length>100&&bytes[0]==0x89){File.WriteAllBytes(f+".part",bytes);File.Move(f+".part",f,true);}}catch{}
  }}finally{tileGate.Release();}
  return File.Exists(f)?f:null;
 }
 // Fetches in the background the tiles of the zoom levels just above and below the view, so + and − are instant.
 static void PrefetchAround(string dir,int z,double cx,double cy,double hw,double hh){
  Task.Run(()=>{try{
   foreach(int zz in new[]{z-1,z+1}){if(zz<0||zz>19)continue;double k=Math.Pow(2,zz-z),fx=cx*k,fy=cy*k,w=hw*k*(zz>z?0.6:1),h=hh*k*(zz>z?0.6:1);int n=1<<zz;
    var list=new List<Task>();
    for(int tx=(int)Math.Floor((fx-w)/256);tx<=(int)Math.Floor((fx+w)/256);tx++)for(int ty=(int)Math.Floor((fy-h)/256);ty<=(int)Math.Floor((fy+h)/256);ty++){if(ty<0||ty>=n||list.Count>=60)continue;int x=((tx%n)+n)%n,y=ty;list.Add(Task.Run(()=>GetTile(dir,zz,x,y)));}
    Task.WaitAll(list.ToArray());}
  }catch{}});
 }
 static string FetchBasemapJson(string request){
  var p=request.Split('|');if(p.Length<4)return null;
  foreach(var old in new[]{"basemap-dark_all","basemap-light_all","basemap-osm"})try{string od=System.IO.Path.Combine(SharedDir(""),old);if(Directory.Exists(od))Directory.Delete(od,true);}catch{}
  int W=int.Parse(p[1]),H=int.Parse(p[2]);double R=double.Parse(p[3],CultureInfo.InvariantCulture);int z=16;
  // centre: home, a device, or a point the map was moved to ("pt:x,y" in Web Mercator world units)
  LoadCenter();double cLat=ctrLat,cLon=ctrLon;
  if(p.Length>4&&p[4].StartsWith("device_tracker.")){if(!findPos.ContainsKey(p[4]))FetchFindJson();if(findPos.TryGetValue(p[4],out var fp)){cLat=fp[0];cLon=fp[1];}else return null;}
  else if(p.Length>4&&p[4].StartsWith("pt:")){var q=p[4].Substring(3).Split(',');double wx=double.Parse(q[0],CultureInfo.InvariantCulture),wy=Math.Max(0.5,Math.Min(255.5,double.Parse(q[1],CultureInfo.InvariantCulture)));cLon=wx/256*360-180;cLat=Math.Atan(Math.Sinh(Math.PI*(1-2*wy/256)))*180/Math.PI;}
  // zoom level whose tiles are shown at or below their own size (sharp): never stretched more than 10 %
  double zlat=cLat*Math.PI/180;
  Func<int,double> scale=zz=>R/400.0*156543.03392*Math.Cos(zlat)/Math.Pow(2,zz);
  while(z<19&&scale(z)>1.1)z++;
  while(z>0&&scale(z)<0.55)z--;
  double latr=cLat*Math.PI/180,world=256*Math.Pow(2,z);
  double cx=(cLon+180)/360*world,cy=(1-Math.Log(Math.Tan(latr)+1/Math.Cos(latr))/Math.PI)/2*world;
  double mpp=156543.03392*Math.Cos(latr)/Math.Pow(2,z),sc=R/400.0*mpp;
  double hw=W/2.0/sc,hh=H/2.0/sc;
  int tx0=(int)Math.Floor((cx-hw)/256),tx1=(int)Math.Floor((cx+hw)/256),ty0=(int)Math.Floor((cy-hh)/256),ty1=(int)Math.Floor((cy+hh)/256);
  if((tx1-tx0+1)*(ty1-ty0+1)>96){Tlog("basemap R="+R+" z="+z+" too many tiles "+(tx1-tx0+1)*(ty1-ty0+1));return null;}
  string dir=SharedDir("basemap-ign");
  // keep the tile cache bounded (about 2,000 tiles, ~75 MB): drop the oldest quarter when it grows past that
  if(++basemapCalls%40==1)Task.Run(()=>{try{var files=new System.IO.DirectoryInfo(dir).GetFiles("*.png");if(files.Length>2000)foreach(var f in files.OrderBy(f=>f.LastWriteTimeUtc).Take(files.Length-1500))f.Delete();}catch{}});
  var jobs=new List<Task<string[]>>();
  int nTiles=1<<z;
  for(int tx=tx0;tx<=tx1;tx++)for(int ty=ty0;ty<=ty1;ty++){if(ty<0||ty>=nTiles)continue;int x=((tx%nTiles)+nTiles)%nTiles,y=ty,place=tx;
   jobs.Add(Task.Run(()=>{string f=GetTile(dir,z,x,y);return f!=null?new[]{f,((int)Math.Round((place*256.0-cx)*sc)).ToString(),((int)Math.Round((y*256.0-cy)*sc)).ToString()}:null;}));}
  var tw=Stopwatch.StartNew();Task.WaitAll(jobs.ToArray());PrefetchAround(dir,z,cx,cy,hw,hh);
  Tlog("basemap R="+R+" z="+z+" tiles="+jobs.Count+" ok="+jobs.Count(j=>j.Result!=null)+" "+tw.ElapsedMilliseconds+"ms");
  var ms=new MemoryStream();
  using(var w=new Utf8JsonWriter(ms)){w.WriteStartObject();w.WriteString("Key",request+(ctrLoaded||p.Length>4?"":"|metro"));w.WriteNumber("Size",(int)Math.Ceiling(256*sc));w.WriteNumber("Missing",jobs.Count(j=>j.Result==null));var cw=Merc(cLat,cLon);w.WriteNumber("CWx",cw[0]);w.WriteNumber("CWy",cw[1]);w.WriteStartArray("Tiles");
   foreach(var j in jobs){var t=j.Result;if(t==null)continue;w.WriteStartArray();w.WriteStringValue(t[0]);w.WriteNumberValue(int.Parse(t[1]));w.WriteNumberValue(int.Parse(t[2]));w.WriteEndArray();}
   w.WriteEndArray();w.WriteEndObject();}
  return System.Text.Encoding.UTF8.GetString(ms.ToArray());
 }
 static void ToastProbe(string text,string mode){
  try{
   if(mode=="status"){Tlog("toast status rc="+notification_status_message_post(text));return;}
   IntPtr n=notification_create(0);if(n==IntPtr.Zero){Tlog("toast create null");return;}
   int a=notification_set_text(n,0,"BelAir OS",null,-1),b=notification_set_text(n,1,text,null,-1);
   int c=notification_set_display_applist(n,mode=="active"?0x1f:0x0f);
   int r=notification_post(n);notification_free(n);
   Tlog("toast "+mode+" set="+a+","+b+","+c+" post="+r);
  }catch(Exception x){Tlog("toast fail "+x.GetType().Name+" "+x.Message);}
 }
 // ---- Panneau Maison: a window over any source, Apple TV included, with three tabs: Maison (scenes, lamps,
 // shutters), Métro (next trains both ways) and Météo. A remote shortcut opens it; while it is open the arrows,
 // OK and Back are grabbed for it, then given back. Home items come from Home. ----
 sealed class PanelItem { public string Kind,Id,Name; public View Card,Dot; public TextLabel State,Label; public int Row,Col,Y=-1; public bool Compact; }
 static QuickLaunch self;
 TextLabel panelClock,panelDate,panelHint;Window panelWin;View panelBody;readonly List<PanelItem> panelItems=new List<PanelItem>();int panelSel,panelTab;Tizen.NUI.Timer panelTimer;DateTime panelLastKey;bool panelHeld;
 readonly System.Collections.Concurrent.ConcurrentQueue<Action> panelUi=new System.Collections.Concurrent.ConcurrentQueue<Action>();
 static readonly string[] panelKeys={"Up","Down","Left","Right","Return","KP_Enter","XF86Back","XF86Exit"};
 static readonly string[] panelTabs={"Maison","Métro","Météo","Bourse","Recettes","Réglages"};const int tabBourse=3;
 int panelW=panelSmallW,panelH=1000;
 static Color WithA(Color c,float a){return new Color(c.R,c.G,c.B,a);}
 static string PanelFile(){return System.IO.Path.Combine(SharedDir("config"),"panel.txt");}
 static void SavePanel(string text){try{if(!string.IsNullOrEmpty(text)&&text.Contains("|"))File.WriteAllText(PanelFile(),text);}catch{}}
 List<string[]> PanelDefs(){
  var l=new List<string[]>();
  try{foreach(var line in File.ReadAllLines(PanelFile())){var p=line.Split('|');if(p.Length==3&&Regex.IsMatch(p[0],"^(scene|light|switch|cover)$")&&Regex.IsMatch(p[1],@"^[a-z_]+\.[a-z0-9_]+$"))l.Add(p);}}catch{}
  return l;
 }
 static TextLabel PL(string t,int x,int y,int w,int h,float size,Color c){return new TextLabel{Text=t,Position2D=new Position2D(x,y),Size2D=new Size2D(w,h),PixelSize=size,TextColor=c,VerticalAlignment=VerticalAlignment.Center,FontFamily=size>=40?"Quiet Inter Display":size>=19?"Quiet Inter Semibold":"Quiet Inter Medium"};}
 Color pWhite=new Color(1,1,1,1),pSoft=new Color(1,1,1,.62f),pFaint=new Color(1,1,1,.45f),pTile=new Color(1,1,1,.10f),pAccent=new Color(1f,.62f,.30f,1),pFocus=new Color(1,1,1,.9f);
 bool pDark=true;string pBase="";const bool usePanelWall=false; // the owner prefers seeing the picture through the panel
 static string ThemeFile(){return System.IO.Path.Combine(SharedDir("config"),"theme.txt");}
 static string WallFileLocal(){return System.IO.Path.Combine(SharedDir("config"),"panel-wall-q.svg");}
 static void SaveTheme(string theme,string wall){
  try{if(!string.IsNullOrEmpty(theme))File.WriteAllText(ThemeFile(),theme);}catch{}
  try{if(!string.IsNullOrEmpty(wall)&&wall.TrimStart().StartsWith("<"))File.WriteAllText(WallFileLocal(),wall);else if(!string.IsNullOrEmpty(wall)&&wall.StartsWith("file:"))File.WriteAllText(WallFileLocal()+".path",wall.Substring(5));}catch{}
 }
 void LoadPanelTheme(){
  var d=new Dictionary<string,string>();try{foreach(var kv in File.ReadAllText(ThemeFile()).Split(';')){var p=kv.Split('=');if(p.Length==2)d[p[0]]=p[1];}}catch{}
  pDark=!d.TryGetValue("dark",out var dk)||dk!="0";
  try{if(d.TryGetValue("accent",out var ac)&&ac.StartsWith("#"))pAccent=new Color(ac);}catch{}
  pBase=d.TryGetValue("base",out var b)?b:"";
  pWhite=pDark?new Color(1,1,1,1):new Color(.07f,.08f,.11f,1);
  pSoft=pDark?new Color(1,1,1,.66f):new Color(.07f,.08f,.11f,.62f);
  pFaint=pDark?new Color(1,1,1,.48f):new Color(.07f,.08f,.11f,.46f);
  pTile=pDark?new Color(.13f,.12f,.14f,.84f):new Color(1,1,1,.86f);
  pFocus=pDark?new Color(1,1,1,.9f):pAccent;
  try{FontClient.Instance.AddCustomFontDirectory("/opt/usr/apps/com.samsung.tv.bixby-promotion/res/quiet-home/fonts");}catch{}
 }
 string PanelWallpaper(){
  try{var d=new Dictionary<string,string>();foreach(var kv in File.ReadAllText(ThemeFile()).Split(';')){var p=kv.Split('=');if(p.Length==2)d[p[0]]=p[1];}
   if(d.TryGetValue("wallpath",out var wp)&&wp.Contains("/com.samsung.tv.quicklaunch/")&&File.Exists(wp))return wp;
   if(!d.ContainsKey("wallpath")&&File.Exists(WallFileLocal()))return WallFileLocal();return "";}catch{}
  return "";
 }
 void TogglePanel(int tab=0){if(panelWin!=null&&panelTab==tab)ClosePanel();else if(panelWin!=null){panelTab=tab;BuildPanelTab(true);}else OpenPanel(tab);}
 void OpenPanel(int tab=0){
  try{
   panelShown=true;panelWin=new Window("BelAirPanel",new Rectangle(1920-panelW-40,40,panelW,panelH),true);
   panelWin.Type=WindowType.Notification;panelWin.SetNotificationLevel(NotificationLevel.High);panelWin.SetAcceptFocus(false);
   panelWin.BackgroundColor=new Color(0,0,0,0);
   LoadPanelTheme();
   // translucent, so the picture behind (Apple TV, TV) stays visible; the room cards carry the contrast
   var root=new View{Size2D=new Size2D(panelW,panelH),BackgroundColor=pDark?new Color(.04f,.05f,.08f,prView!=null?.93f:.76f):new Color(.97f,.97f,.98f,prView!=null?.95f:.80f),CornerRadius=new Vector4(44,44,44,44),BorderlineWidth=1.5f,BorderlineColor=pDark?new Color(1,1,1,.18f):new Color(0,0,0,.08f),ClippingMode=ClippingModeType.ClipChildren};
   panelWin.Add(root);
   // BelAir OS's own wallpaper, cropped to the panel, under the same veil as its inner pages
   string wall=usePanelWall?PanelWallpaper():"";Tlog("panel theme dark="+pDark+" wall="+(wall==""?"none":wall+" "+(File.Exists(wall)?new FileInfo(wall).Length:0)));
   if(wall!=""){root.Add(new ImageView{ResourceUrl=wall,Position2D=new Position2D(-(1920-panelW-40),-40),Size2D=new Size2D(1920,1080),FittingMode=FittingModeType.ScaleToFill});
    Color veil=pDark?new Color(.03f,.04f,.07f,.62f):new Color(.97f,.97f,.98f,.64f);
    try{if(pBase.StartsWith("#")){var bc=new Color(pBase);veil=new Color(bc.R,bc.G,bc.B,pDark?.70f:.74f);}}catch{}
    root.Add(new View{Size2D=new Size2D(panelW,panelH),BackgroundColor=veil});}
   panelClock=PL(DateTime.Now.ToString("HH:mm"),40,22,300,60,46,pWhite);root.Add(panelClock);
   panelDate=PL(FrenchDay(DateTime.Now.ToString("yyyy-MM-dd")),42,76,320,28,17,pSoft);root.Add(panelDate);
   panelHint=PL("",0,panelH-50,panelW,30,17,pFaint);panelHint.HorizontalAlignment=HorizontalAlignment.Center;root.Add(panelHint);
   panelBody=new View{Position2D=new Position2D(0,0),Size2D=new Size2D(panelW,panelH)};root.Add(panelBody);
   panelTab=Math.Max(0,Math.Min(panelTabs.Length-1,tab));BuildPanelTab(true);
   panelWin.KeyEvent+=OnPanelKey;panelWin.Show();
   // compositor blur of the picture behind the panel (Tizen 10 NUI); the panel stays translucent over it
   try{panelWin.BlurInfo=new WindowBlurInfo(WindowBlurType.Background,80,44);Tlog("panel blur on");}catch(Exception bx){Tlog("panel blur "+bx.GetType().Name);}
   IntPtr hnd=NativeWindow(panelWin);int grabbedKeys=0;
   if(hnd!=IntPtr.Zero)foreach(var k in panelKeys)if(ecore_wl2_window_keygrab_set(hnd,k,0,0,0,grabOverride)||ecore_wl2_window_keygrab_set(hnd,k,0,0,0,grabExclusive))grabbedKeys++;
   panelLastKey=DateTime.UtcNow;
   if(!panelHeld){panelHeld=true;System.Threading.Interlocked.Increment(ref haBusy);}KeepWarm();
   panelTimer=new Tizen.NUI.Timer(150);panelTimer.Tick+=(o,e)=>{while(panelUi.TryDequeue(out var a))try{a();}catch{}if(panelClock!=null){string hm=DateTime.Now.ToString("HH:mm");if(panelClock.Text!=hm){panelClock.Text=hm;panelDate.Text=FrenchDay(DateTime.Now.ToString("yyyy-MM-dd"));}}if(panelWin!=null&&(DateTime.UtcNow-panelLastKey).TotalSeconds>PanelIdleLimit()){ClosePanel();return false;}if(panelWin!=null&&panelTab==tabBourse&&panelLamp==null)BourseTick();return panelWin!=null;};panelTimer.Start();
   Tlog("panel open keys="+grabbedKeys);
  }catch(Exception x){Tlog("panel fail "+x.GetType().Name+" "+x.Message);ClosePanel();}
 }
 // Rebuilds the tab row and the content of the current tab; focus starts on the tab row.
 void BuildPanelTab(bool focusTabs){
  panelLamp=null;bourseDetail=null;ddChart=null;
  while(panelBody.ChildCount>0){var c=panelBody.GetChildAt(0);panelBody.Remove(c);c.Dispose();}
  panelItems.Clear();
  int tx=panelW-40;bool bigRecipe=prView!=null&&panelTab==tabRecipes;
  for(int i=panelTabs.Length-1;i>=0&&!bigRecipe;i--){int tw=18+(int)(panelTabs[i].Length*10.5);tx-=tw;
   bool act=i==panelTab;var t=new View{Position2D=new Position2D(tx,32),Size2D=new Size2D(tw,48),CornerRadius=new Vector4(24,24,24,24),BackgroundColor=act?(pDark?new Color(1,1,1,.94f):pAccent):pTile};
   var l=PL(panelTabs[i],0,0,tw,48,17,act?(pDark?new Color(.07f,.08f,.12f,1):new Color(1,1,1,1)):pWhite);l.HorizontalAlignment=HorizontalAlignment.Center;t.Add(l);panelBody.Add(t);
   panelItems.Add(new PanelItem{Kind="tab",Id=i.ToString(),Name=panelTabs[i],Card=t,Row=-1,Col=i});tx-=8;}
  if(panelHint!=null)panelHint.Text=panelTab==tabBourse?"←/→ onglets ou période · ↑/↓ choisir · OK fiche détaillée · Retour":"←/→ onglets · ↑/↓ choisir · OK détails · OK long allumer/éteindre · Retour";
  if(panelTab==0)BuildHomeTab();else if(panelTab==1)BuildMetroTab();else if(panelTab==2)BuildWeatherTab();else if(panelTab==tabBourse)BuildBourseTab();else if(panelTab==tabRecipes)BuildRecipesTab();else BuildSettingsTab();
  panelSel=focusTabs?panelItems.FindIndex(x=>x.Kind=="tab"&&x.Col==panelTab):Math.Max(0,panelItems.FindIndex(x=>x.Kind!="tab"));
  PaintPanel();
 }
 // Maison tab: one card per room (as in Apple Home / Home Assistant area cards), two columns. Each device is a
 // row: dot, name, state on the right. Lamps first, then the room's shutter. Unknown rooms go under "Autres".
 static readonly string[] roomOrder={"Salon","Cuisine","Chambre","Bureau","Couloir","Entrée","Salle de bain"};
 // Rooms come from Home Assistant's areas (one template call, cached); the "Room · Lamp" name is the fallback.
 static readonly Dictionary<string,string> haAreas=new Dictionary<string,string>();static bool areasLoaded;static DateTime areasAsked=DateTime.MinValue;
 static string AreasFile(){return System.IO.Path.Combine(SharedDir("config"),"areas.txt");}
 static void LoadAreas(){if(areasLoaded)return;areasLoaded=true;try{foreach(var l in File.ReadAllLines(AreasFile())){int i=l.IndexOf('=');if(i>0)haAreas[l.Substring(0,i)]=l.Substring(i+1);}}catch{}}
 static bool FetchAreas(IEnumerable<string> ids){
  try{
   var list=ids.Where(x=>Regex.IsMatch(x,@"^[a-z_]+\.[a-z0-9_]+$")).ToList();if(list.Count==0)return false;
   string tpl="{{ {"+string.Join(",",list.Select(x=>"'"+x+"': (area_name('"+x+"') or '')"))+"} | tojson }}";
   string raw=HaPostJson("/api/template",JsonSerializer.Serialize(new{template=tpl}));if(raw==null)return false;
   var next=new Dictionary<string,string>();
   using(var doc=JsonDocument.Parse(raw))foreach(var p in doc.RootElement.EnumerateObject())next[p.Name]=p.Value.GetString()??"";
   bool changed=next.Count!=haAreas.Count||next.Any(kv=>!haAreas.TryGetValue(kv.Key,out var v)||v!=kv.Value);
   if(changed){lock(haAreas){haAreas.Clear();foreach(var kv in next)haAreas[kv.Key]=kv.Value;}try{File.WriteAllLines(AreasFile(),next.Select(kv=>kv.Key+"="+kv.Value));}catch{}}
   Tlog("areas "+next.Count+(changed?" changed":" same"));return changed;
  }catch(Exception x){Tlog("areas "+x.GetType().Name);return false;}
 }
 static string RoomOf(string name,string id=null){
  if(id!=null){string a;lock(haAreas){haAreas.TryGetValue(id,out a);}if(!string.IsNullOrWhiteSpace(a))return a;}
  int i=name.IndexOf(" · ");string head=i>0?name.Substring(0,i):name;return roomOrder.Contains(head)?head:"Autres";
 }
 static string ShortName(string name,string room){
  if(room=="Autres")return name;
  int sep=name.IndexOf(" · ");if(sep>0)return name.Substring(sep+3);
  if(name==room||roomOrder.Contains(name))return "Lumière";
  return name;
 }
 void BuildHomeTab(){
  var defs=PanelDefs();int w=panelW;
  if(defs.Count==0){panelBody.Add(PL("Ouvrez BelAir OS une fois pour charger la maison.",40,140,w-80,40,22,pSoft));return;}
  var items=defs.Where(d=>d[0]=="light"||d[0]=="switch"||d[0]=="cover").ToList();
  LoadAreas();
  if((DateTime.UtcNow-areasAsked).TotalSeconds>20){areasAsked=DateTime.UtcNow;var ids=items.Select(d=>d[1]).ToList();int tab=panelTab;
   Task.Run(()=>{if(FetchAreas(ids))panelUi.Enqueue(()=>{if(panelWin!=null&&panelTab==tab&&panelLamp==null){string keep=panelSel>=0&&panelSel<panelItems.Count?panelItems[panelSel].Id:null;BuildPanelTab(false);int j=panelItems.FindIndex(x=>x.Id==keep);if(j>=0){panelSel=j;PaintPanel();}}});});}
  var rooms=items.Select(d=>RoomOf(d[2],d[1])).Distinct().OrderBy(r=>{int i=Array.IndexOf(roomOrder,r);return i<0?(r=="Autres"?100:50):i;}).ThenBy(r=>r).ToList();
  int gap=14,cw=(w-80-gap)/2,rh=44,top=112;
  // scenes row: Home Assistant scenes plus "Tamisé" (living room and kitchen at minimum, orange lamp off)
  var scenes=defs.Where(d=>d[0]=="scene").Select(d=>new[]{"scene",d[1],d[2]}).ToList();scenes.Add(new[]{"dim","dim","Tamisé"});
  {int n=scenes.Count,sw=(w-80-(n-1)*10)/n;
   for(int i=0;i<n;i++){var sc=scenes[i];var it=new PanelItem{Kind=sc[0],Id=sc[1],Name=sc[2],Col=10+i,Y=top};
    string glyph=sc[1].Contains("bonjour")?"☀":sc[1].Contains("nuit")?"☾":sc[1].Contains("film")?"▶":sc[1].Contains("pause")?"❚❚":"◐";
    it.Card=new View{Position2D=new Position2D(40+i*(sw+10),top),Size2D=new Size2D(sw,56),CornerRadius=new Vector4(18,18,18,18),BackgroundColor=pDark?new Color(.10f,.10f,.12f,.90f):new Color(1,1,1,.92f)};
    var lb=PL(glyph+"  "+sc[2],0,0,sw,56,17,pWhite);lb.HorizontalAlignment=HorizontalAlignment.Center;it.Card.Add(lb);
    panelBody.Add(it.Card);panelItems.Add(it);}
   top+=56+14;}
  int[] colY={top,top};
  var cardBg=pDark?new Color(.10f,.10f,.12f,.90f):new Color(1,1,1,.92f);
  foreach(var room in rooms){
   var list=items.Where(d=>RoomOf(d[2],d[1])==room).OrderBy(d=>d[0]=="cover"?1:0).ToList();
   int col=colY[0]<=colY[1]?0:1,x=40+col*(cw+gap),y=colY[col],h=50+list.Count*rh+10;
   var card=new View{Position2D=new Position2D(x,y),Size2D=new Size2D(cw,h),CornerRadius=new Vector4(24,24,24,24),BackgroundColor=cardBg,BorderlineWidth=1,BorderlineColor=pDark?new Color(1,1,1,.10f):new Color(0,0,0,.06f)};
   panelBody.Add(card);
   // header row: the room's name and an on/off switch for all its lamps and plugs
   var head=new PanelItem{Kind="room",Id=room,Name=room,Col=col,Y=y,Compact=true};
   head.Card=new View{Position2D=new Position2D(8,6),Size2D=new Size2D(cw-16,40),CornerRadius=new Vector4(14,14,14,14),BackgroundColor=new Color(0,0,0,0)};
   head.Card.Add(PL(room,10,0,cw-150,40,22,pWhite));
   head.State=PL("…",cw-16-130,0,120,40,15,pSoft);head.State.HorizontalAlignment=HorizontalAlignment.End;head.Card.Add(head.State);
   card.Add(head.Card);if(list.Any(d=>d[0]!="cover"))panelItems.Add(head);
   for(int i=0;i<list.Count;i++){var d=list[i];bool cover=d[0]=="cover";int ry=50+i*rh;
    var it=new PanelItem{Kind=d[0],Id=d[1],Name=d[2],Col=col,Y=y+ry,Compact=true};
    it.Card=new View{Position2D=new Position2D(8,ry),Size2D=new Size2D(cw-16,rh-4),CornerRadius=new Vector4(14,14,14,14),BackgroundColor=new Color(0,0,0,0)};
    if(cover){var g=PL("▤",10,0,24,rh-4,18,pSoft);it.Card.Add(g);}
    else{it.Dot=new View{Position2D=new Position2D(12,(rh-4-14)/2),Size2D=new Size2D(14,14),CornerRadius=new Vector4(7,7,7,7),BackgroundColor=new Color(1,1,1,.22f)};it.Card.Add(it.Dot);}
    it.Label=PL(cover?"Volet":ShortName(d[2],room),38,0,cw-16-38-110,rh-4,18,pWhite);it.Card.Add(it.Label);
    it.State=PL("…",cw-16-120,0,110,rh-4,16,pSoft);it.State.HorizontalAlignment=HorizontalAlignment.End;it.Card.Add(it.State);
    card.Add(it.Card);panelItems.Add(it);}
   colY[col]+=h+gap;}
  RefreshPanelStates();
 }
 void BuildMetroTab(){
  var info=PL("Chargement…",40,120,panelW-80,40,22,pSoft);panelBody.Add(info);int tab=panelTab;
  Task.Run(()=>{MetroSummary m=null;try{m=FetchMetro();}catch{}
   panelUi.Enqueue(()=>{if(panelWin==null||panelTab!=tab)return;info.Text="";
    if(m==null||!m.Available||m.Next.Count==0){info.Text="Prochains passages indisponibles.";return;}
    var badge=new View{Position2D=new Position2D(40,122),Size2D=new Size2D(40,40),CornerRadius=new Vector4(20,20,20,20),BackgroundColor=new Color(.43f,.79f,.59f,1)};var bl=PL("6",0,0,40,40,22,new Color(.05f,.1f,.08f,1));bl.HorizontalAlignment=HorizontalAlignment.Center;badge.Add(bl);panelBody.Add(badge);
    panelBody.Add(PL("Bel-Air · prochains passages",94,122,600,40,22,pWhite));
    int y=184;
    foreach(var g in m.Next.GroupBy(d=>d.Destination).Take(2)){
     var card=new View{Position2D=new Position2D(40,y),Size2D=new Size2D(panelW-80,170),CornerRadius=new Vector4(24,24,24,24),BackgroundColor=pTile};
     card.Add(PL("→ "+g.Key,26,16,panelW-140,36,26,pWhite));
     var first=g.First();card.Add(PL(first.AtStop?"À quai":first.Minutes<=0?"< 1 min":first.Minutes+" min",26,58,320,70,56,pWhite));
     if(first.Time!=""){var tl=PL("à "+first.Time,panelW-80-220,70,200,50,30,pSoft);tl.HorizontalAlignment=HorizontalAlignment.End;card.Add(tl);}
     var next=string.Join(" · ",g.Skip(1).Take(2).Select(d=>d.Minutes+" min"+(d.Time!=""?" ("+d.Time+")":"")));
     card.Add(PL((next!=""?"puis "+next:"")+(first.Realtime?"":" · horaire théorique"),26,124,panelW-140,30,19,pSoft));
     panelBody.Add(card);y+=190;}
    DateTimeOffset up;string when=DateTimeOffset.TryParse(m.Updated,CultureInfo.InvariantCulture,DateTimeStyles.None,out up)?up.ToLocalTime().ToString("HH:mm"):DateTime.Now.ToString("HH:mm");
    panelBody.Add(PL("Mis à jour à "+when,42,y+4,600,28,17,pFaint));});});
 }
 void BuildWeatherTab(){
  var info=PL("Chargement…",40,120,panelW-80,40,22,pSoft);panelBody.Add(info);int tab=panelTab;
  Task.Run(()=>{WeatherSummary wsum=null;try{wsum=FetchWeather();}catch{}
   panelUi.Enqueue(()=>{if(panelWin==null||panelTab!=tab)return;info.Text="";
    if(wsum==null||wsum.Temperature=="--°"){info.Text="Météo indisponible.";return;}
    panelBody.Add(PL("MÉTÉO · PARIS",42,112,600,28,18,pFaint));
    panelBody.Add(WxIcon(wsum.Code,40,146,104));
    panelBody.Add(PL(wsum.Temperature,160,146,200,110,96,pWhite));
    panelBody.Add(PL(wsum.Condition,380,160,panelW-420,40,28,pWhite));
    panelBody.Add(PL((wsum.High!=""?"Max "+wsum.High:"")+(wsum.Low!=""?" · Min "+wsum.Low:""),380,204,panelW-420,32,21,pSoft));
    int y=272,n=Math.Min(6,wsum.Hours.Count),cw=(panelW-80-(Math.Max(1,n)-1)*10)/Math.Max(1,n);
    if(n>0){panelBody.Add(PL("PROCHAINES HEURES",42,y,600,28,18,pFaint));y+=36;
     for(int i=0;i<n;i++){var h=wsum.Hours[i];var c=new View{Position2D=new Position2D(40+i*(cw+10),y),Size2D=new Size2D(cw,130),CornerRadius=new Vector4(20,20,20,20),BackgroundColor=pTile};
      var a=PL(h.Time,0,10,cw,30,18,pSoft);a.HorizontalAlignment=HorizontalAlignment.Center;c.Add(a);
      c.Add(WxIcon(h.Code,(cw-36)/2,32,36));
      var b=PL(h.Temperature,0,62,cw,34,28,pWhite);b.HorizontalAlignment=HorizontalAlignment.Center;c.Add(b);
      var d=PL("💧 "+h.Precipitation,0,98,cw,26,15,pSoft);d.HorizontalAlignment=HorizontalAlignment.Center;c.Add(d);panelBody.Add(c);}
     y+=146;}
    // tomorrow in detail: five moments with temperature, feels-like, rain and wind
    string tmr=DateTime.Now.AddDays(1).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    var slots=wsum.Hours.Where(hh=>hh.Day==tmr&&(hh.Time=="08:00"||hh.Time=="11:00"||hh.Time=="14:00"||hh.Time=="17:00"||hh.Time=="20:00")).ToList();
    if(slots.Count>0){var td=wsum.Days.FirstOrDefault(dd=>dd.Date==tmr);
     panelBody.Add(PL("DEMAIN · "+FrenchDay(tmr).ToUpperInvariant()+(td!=null?" · "+td.Condition.ToUpperInvariant()+" · "+td.High+" / "+td.Low:""),42,y,panelW-84,28,17,pFaint));y+=36;
     int sw=(panelW-80-(slots.Count-1)*10)/slots.Count;
     for(int i=0;i<slots.Count;i++){var hh=slots[i];var c=new View{Position2D=new Position2D(40+i*(sw+10),y),Size2D=new Size2D(sw,176),CornerRadius=new Vector4(20,20,20,20),BackgroundColor=pTile};
      var a1=PL(hh.Time.Substring(0,2)+" h",0,8,sw,28,18,pSoft);a1.HorizontalAlignment=HorizontalAlignment.Center;c.Add(a1);
      c.Add(WxIcon(hh.Code,(sw-40)/2,32,40));
      var a3=PL(hh.Temperature,0,68,sw,38,30,pWhite);a3.HorizontalAlignment=HorizontalAlignment.Center;c.Add(a3);
      var a4=PL("ressenti "+hh.FeelsLike,0,104,sw,22,14,pSoft);a4.HorizontalAlignment=HorizontalAlignment.Center;c.Add(a4);
      var a5=PL("💧 "+hh.Precipitation+"  💨 "+hh.Wind,0,128,sw,22,14,pSoft);a5.HorizontalAlignment=HorizontalAlignment.Center;c.Add(a5);
      var a6=PL("km/h",0,148,sw,20,12,pFaint);a6.HorizontalAlignment=HorizontalAlignment.Center;c.Add(a6);
      panelBody.Add(c);}
     y+=176+22;}
    var later=wsum.Days.Where(dd=>string.CompareOrdinal(dd.Date,tmr)>0).Take(3).ToList();int m=later.Count;
    if(m>0){panelBody.Add(PL("ENSUITE",42,y,600,28,18,pFaint));y+=36;
     for(int i=0;i<m;i++){var dd=later[i];var r=new View{Position2D=new Position2D(40,y),Size2D=new Size2D(panelW-80,56),CornerRadius=new Vector4(16,16,16,16),BackgroundColor=pTile};
      r.Add(WxIcon(dd.Code,14,8,40));r.Add(PL(FrenchDay(dd.Date),62,0,280,56,20,pWhite));r.Add(PL(dd.Condition,340,0,220,56,18,pSoft));
      var t=PL(dd.High+" / "+dd.Low,panelW-80-200,0,180,56,20,pWhite);t.HorizontalAlignment=HorizontalAlignment.End;r.Add(t);panelBody.Add(r);y+=64;}}});});
 }
 // ---- Bourse tab: the quotes of BelAir OS's Bourse page. The focused quote's chart on top (←/→ change the period), one
 // row per quote under it with today's line and change. OK opens the quote's sheet in the panel: price, chart over a
 // chosen period with its scale, the key figures and the recent performance. ----
 static readonly string[] bRangeIds={"1d","5d","1mo","6mo","1y","max"},bRangeChips={"1J","5J","1M","6M","1A","Max"};
 static readonly string[] dRangeIds={"1d","5d","1mo","3mo","6mo","ytd","1y","5y","max"};
 static readonly Dictionary<string,string> rangePeriod=new Dictionary<string,string>{{"1d","aujourd’hui"},{"5d","sur 5 jours"},{"1mo","sur 1 mois"},{"3mo","sur 3 mois"},{"6mo","sur 6 mois"},{"ytd","depuis le 1er janvier"},{"1y","sur 1 an"},{"5y","sur 5 ans"},{"max","depuis l’origine"}};
 static readonly int[] heroToDetail={0,1,2,4,6,8};
 static readonly HashSet<string> bUsd=new HashSet<string>{"QQQ","NVDA","AMD","MU","SNDK","GOOGL","AAPL","GC=F","HG=F"};
 static readonly HashSet<string> bGroupEnd=new HashSet<string>{"QQQ","AAPL"}; // small gaps after the indices and after the shares
 static readonly CultureInfo frCulture=CultureInfo.GetCultureInfo("fr-FR");
 static string bourseSym="^FCHI";static int bourseRange,detailRange;
 sealed class BourseRow{public TextLabel Price,Pct;public View Pill;public ImageView Spark;}
 readonly Dictionary<string,BourseRow> bourseRows=new Dictionary<string,BourseRow>();readonly List<string> bourseOrder=new List<string>();
 readonly HashSet<string> bourseLoadingKeys=new HashSet<string>(),bourseFailedKeys=new HashSet<string>();
 View bourseHero;View[] bhChips;ImageView bhChart;TextLabel bhName,bhStatus,bhPrice,bhChange,bhPeriod,bhHi,bhLo,bhFrom,bhTo,bhInfo;
 string bourseShown="";bool bourseLoading;DateTime bourseAsked=DateTime.MinValue;
 string bourseDetail,detailShown="";ImageView ddChart;TextLabel ddName,ddSub,ddPrice,ddChange,ddPeriod,ddInfo;readonly List<View> ddChips=new List<View>();
 readonly TextLabel[] ddGrid=new TextLabel[4],ddX=new TextLabel[4],ddStat=new TextLabel[8],ddPerf=new TextLabel[4];
 static string BNum(double v){return (Math.Abs(v)<20?v.ToString("N4",frCulture):v.ToString("N2",frCulture)).Replace(' ',' ').Replace(' ',' ');}
 static string BPrice(string sym,double v){return bUsd.Contains(sym)?BNum(v)+" $":BNum(v);}
 static double BPct(MarketQuote q){return q.Previous>0?(q.Price-q.Previous)/q.Previous*100:0;}
 static string BPctText(double p){return (p>=0?"+":"−")+Math.Abs(p).ToString("0.00",frCulture)+" %";}
 static string BVol(double v){return v<=0?"—":v>=1e9?(v/1e9).ToString("0.##",frCulture)+" Md":v>=1e6?(v/1e6).ToString("0.#",frCulture)+" M":v>=1e3?(v/1e3).ToString("0",frCulture)+" k":v.ToString("0",frCulture);}
 Color BColor(double p){return p>=0?(pDark?new Color(.47f,.93f,.66f,1):new Color(.10f,.55f,.30f,1)):(pDark?new Color(1f,.55f,.52f,1):new Color(.78f,.16f,.13f,1));}
 string BHex(double p){return p>=0?(pDark?"#78EDA8":"#1A8C4D"):(pDark?"#FF8C85":"#C72921");}
 // The day's chart spans the whole session (as in Apple's Stocks) when Yahoo gives its hours and the points fall inside.
 static void BSession(MarketQuote q,out long x0,out long x1){
  x0=x1=0;int n=q.Times.Count;
  if(q.Start>0&&q.End>q.Start&&n>1&&n==q.Points.Count&&q.Times[0]>=q.Start-3600&&q.Times[n-1]<=q.End+3600){x0=Math.Min(q.Start,q.Times[0]);x1=Math.Max(q.End,q.Times[n-1]);}
 }
 static string BTime(long unix,string range){
  var t=DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime();
  switch(range){case "1d":return t.ToString("HH:mm");case "5d":return t.ToString("ddd d",frCulture);case "1mo":case "3mo":return t.ToString("d MMM",frCulture);
   case "6mo":case "ytd":case "1y":return t.ToString("MMM yy",frCulture);default:return t.ToString("yyyy");}
 }
 static string BStatus(MarketQuote q){
  if(q.Time<=0)return "";var at=DateTimeOffset.FromUnixTimeSeconds(q.Time);var t=at.ToLocalTime();
  if((DateTimeOffset.UtcNow-at).TotalMinutes<20)return "En direct · "+t.ToString("HH:mm");
  string day=t.Date==DateTime.Today?"aujourd’hui":t.Date==DateTime.Today.AddDays(-1)?"hier":t.ToString("ddd d MMM",frCulture);
  return "Clôture "+day+" à "+t.ToString("HH:mm");
 }
 // Line chart as an SVG named after its content, so the image cache never shows an old chart. With grid>0, that many
 // bands of light horizontal lines; lo/hi are the values at the bottom and top of the drawing area.
 static string ChartFile(List<double> pts,List<long> times,double baseline,long x0,long x1,int w,int h,string stroke,double width,bool area,string baseColor){return ChartFile(pts,times,baseline,x0,x1,w,h,stroke,width,area,baseColor,0,out _,out _);}
 static string ChartFile(List<double> pts,List<long> times,double baseline,long x0,long x1,int w,int h,string stroke,double width,bool area,string baseColor,int grid,out double lo,out double hi){
  lo=hi=0;if(pts==null||pts.Count<2)return "";
  try{
   var inv=CultureInfo.InvariantCulture;int n=pts.Count;bool byTime=x1>x0&&x0>0&&times!=null&&times.Count==n;
   double min=pts.Min(),max=pts.Max();if(baseline>0){min=Math.Min(min,baseline);max=Math.Max(max,baseline);}
   if(max-min<1e-9){max+=1;min-=1;}double pad=(max-min)*.06;min-=pad;max+=pad;double m=width+1;lo=min;hi=max;
   Func<int,double> X=i=>m+(w-2*m)*(byTime?(double)(times[i]-x0)/(x1-x0):(double)i/(n-1));
   Func<double,double> Y=v=>m+(h-2*m)*(max-v)/(max-min);
   Func<double,string> F=v=>v.ToString("0.#",inv);
   var line=new System.Text.StringBuilder();
   for(int i=0;i<n;i++)line.Append(i==0?'M':'L').Append(F(X(i))).Append(',').Append(F(Y(pts[i])));
   var svg=new System.Text.StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\""+w+"\" height=\""+h+"\" viewBox=\"0 0 "+w+" "+h+"\">");
   for(int k=0;k<=grid&&grid>0;k++)svg.Append("<path d=\"M0,"+F(m+(h-2*m)*k/grid)+"H"+w+"\" stroke=\""+baseColor+"\" stroke-opacity=\".10\" stroke-width=\"1\"/>");
   if(area)svg.Append("<defs><linearGradient id=\"g\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"1\"><stop offset=\"0\" stop-color=\""+stroke+"\" stop-opacity=\".34\"/><stop offset=\"1\" stop-color=\""+stroke+"\" stop-opacity=\"0\"/></linearGradient></defs>")
    .Append("<path d=\""+line+"L"+F(X(n-1))+","+h+"L"+F(X(0))+","+h+"Z\" fill=\"url(#g)\"/>");
   if(baseline>0)svg.Append("<path d=\"M"+F(m)+","+F(Y(baseline))+"H"+F(w-m)+"\" stroke=\""+baseColor+"\" stroke-opacity=\".35\" stroke-width=\""+(width>=3?"1.5":"1")+"\" stroke-dasharray=\""+(width>=3?"6 6":"3 3")+"\"/>");
   svg.Append("<path d=\""+line+"\" fill=\"none\" stroke=\""+stroke+"\" stroke-width=\""+F(width)+"\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/></svg>");
   string text=svg.ToString(),file=System.IO.Path.Combine(SharedDir("bourse-svg"),Hash(text)+".svg");
   if(!File.Exists(file))File.WriteAllText(file,text);else File.SetLastWriteTimeUtc(file,DateTime.UtcNow); // kept by the pruning
   return file;
  }catch{return "";}
 }
 // History for a period: the cached one (stale is set when it should be fetched again).
 static MarketQuote SeriesMemo(string sym,string range,out bool stale){
  stale=true;lock(seriesMemo){if(seriesMemo.TryGetValue(sym+"|"+range,out var m)){stale=(DateTime.UtcNow-m.Item2).TotalMinutes>=(range=="5d"?5:15);return m.Item1;}}return null;
 }
 void BuildBourseTab(){
  bourseRows.Clear();bourseOrder.Clear();bourseHero=null;bhInfo=null;bourseShown="";
  var quotes=CachedMarkets();
  if(quotes==null||quotes.Count==0){bhInfo=PL("Chargement des cours…",40,120,panelW-80,40,22,pSoft);panelBody.Add(bhInfo);}
  else{
   if(!quotes.Any(q=>q.Symbol==bourseSym))bourseSym=quotes[0].Symbol;
   BuildBourseHero();
   int y=432,w=panelW-80;
   for(int i=0;i<quotes.Count;i++){var q=quotes[i];
    var it=new PanelItem{Kind="quote",Id=q.Symbol,Name=q.Name,Row=i,Col=0,Compact=true};
    it.Card=new View{Position2D=new Position2D(40,y),Size2D=new Size2D(w,36),CornerRadius=new Vector4(12,12,12,12),BackgroundColor=new Color(0,0,0,0)};
    it.Card.Add(PL(q.Name,14,0,256,36,18,pWhite));
    var row=new BourseRow{Spark=new ImageView{Position2D=new Position2D(282,5),Size2D=new Size2D(140,26)}};it.Card.Add(row.Spark);
    row.Price=PL("",430,0,130,36,18,pWhite);row.Price.HorizontalAlignment=HorizontalAlignment.End;it.Card.Add(row.Price);
    row.Pill=new View{Position2D=new Position2D(w-126,5),Size2D=new Size2D(112,26),CornerRadius=new Vector4(13,13,13,13)};
    row.Pct=PL("",0,0,112,26,16,pWhite);row.Pct.HorizontalAlignment=HorizontalAlignment.Center;row.Pill.Add(row.Pct);it.Card.Add(row.Pill);
    bourseRows[q.Symbol]=row;bourseOrder.Add(q.Symbol);panelBody.Add(it.Card);panelItems.Add(it);
    y+=38+(bGroupEnd.Contains(q.Symbol)?6:0);}
   PaintBourseRows(quotes);
  }
  if(MarketAge()>60)BourseRefresh();
 }
 void BuildBourseHero(){
  int w=panelW-80,h=304,cw=w-24-24-100;
  bourseHero=new View{Position2D=new Position2D(40,112),Size2D=new Size2D(w,h),CornerRadius=new Vector4(28,28,28,28),BackgroundColor=pTile};panelBody.Add(bourseHero);
  bhName=PL("",24,14,300,36,24,pWhite);bourseHero.Add(bhName);
  bhStatus=PL("",24,48,420,24,15,pSoft);bourseHero.Add(bhStatus);
  bhChips=new View[6];int cx=w-24-(6*52+5*6);
  for(int i=0;i<6;i++){var c=new View{Position2D=new Position2D(cx+i*58,18),Size2D=new Size2D(52,30),CornerRadius=new Vector4(15,15,15,15)};
   var l=PL(bRangeChips[i],0,0,52,30,15,pSoft);l.HorizontalAlignment=HorizontalAlignment.Center;c.Add(l);bourseHero.Add(c);bhChips[i]=c;}
  bhPrice=PL("",24,78,340,62,50,pWhite);bourseHero.Add(bhPrice);
  bhChange=PL("",w-24-320,84,320,30,22,pWhite);bhChange.HorizontalAlignment=HorizontalAlignment.End;bourseHero.Add(bhChange);
  bhPeriod=PL("",w-24-320,114,320,22,15,pSoft);bhPeriod.HorizontalAlignment=HorizontalAlignment.End;bourseHero.Add(bhPeriod);
  bhChart=new ImageView{Position2D=new Position2D(24,152),Size2D=new Size2D(cw,112)};bourseHero.Add(bhChart);
  bhHi=PL("",w-24-94,150,94,22,14,pSoft);bhHi.HorizontalAlignment=HorizontalAlignment.End;bourseHero.Add(bhHi);
  bhLo=PL("",w-24-94,242,94,22,14,pSoft);bhLo.HorizontalAlignment=HorizontalAlignment.End;bourseHero.Add(bhLo);
  bhFrom=PL("",24,270,250,22,14,pFaint);bourseHero.Add(bhFrom);
  bhTo=PL("",24+cw-250,270,250,22,14,pFaint);bhTo.HorizontalAlignment=HorizontalAlignment.End;bourseHero.Add(bhTo);
  bhInfo=PL("",24,152,cw,112,18,pSoft);bhInfo.HorizontalAlignment=HorizontalAlignment.Center;bourseHero.Add(bhInfo);
  BourseShow(bourseSym,true);
 }
 void PaintBourseRows(List<MarketQuote> quotes){
  string baseColor=pDark?"#FFFFFF":"#000000";
  foreach(var q in quotes){
   if(!bourseRows.TryGetValue(q.Symbol,out var r))continue;double p=BPct(q);var c=BColor(p);
   r.Price.Text=BPrice(q.Symbol,q.Price);r.Pct.Text=BPctText(p);r.Pct.TextColor=c;r.Pill.BackgroundColor=new Color(c.R,c.G,c.B,pDark?.16f:.12f);
   BSession(q,out long x0,out long x1);string f=ChartFile(q.Points,q.Times,q.Previous,x0,x1,140,26,BHex(p),2,false,baseColor);
   if(f!=""&&r.Spark.ResourceUrl!=f)r.Spark.ResourceUrl=f;}
 }
 // Chart of the focused quote above the list. Today's numbers come from the live quote; longer periods from the history.
 void BourseShow(string sym,bool force){
  if(bourseHero==null)return;
  string rid=bRangeIds[bourseRange],key=sym+"|"+rid;if(!force&&key==bourseShown)return;
  var live=CachedMarkets()?.FirstOrDefault(x=>x.Symbol==sym);if(live==null)return;
  bourseSym=sym;bourseShown=key;
  for(int i=0;i<6;i++){bool a=i==bourseRange;bhChips[i].BackgroundColor=a?(pDark?new Color(1,1,1,.92f):pAccent):new Color(0,0,0,0);
   if(bhChips[i].GetChildAt(0) is TextLabel cl)cl.TextColor=a?(pDark?new Color(.07f,.08f,.12f,1):new Color(1,1,1,1)):pSoft;}
  bhName.Text=live.Name;bhPrice.Text=BPrice(sym,live.Price);
  bhStatus.Text=BStatus(live)+(bourseRange==0&&live.Previous>0?" · veille "+BNum(live.Previous):"");
  bhPeriod.Text=rangePeriod[rid];
  var q=live;
  if(bourseRange>0){
   var memo=SeriesMemo(sym,rid,out bool stale);
   if(stale&&!bourseFailedKeys.Contains(key))BourseLoadSeries(sym,rid);
   if(memo==null){bhChart.ResourceUrl="";bhChange.Text="";bhHi.Text=bhLo.Text=bhFrom.Text=bhTo.Text="";
    bhInfo.Text=bourseFailedKeys.Contains(key)?"Historique indisponible pour l’instant":"Chargement…";return;}
   q=memo;
  }
  double prev=q.Previous,d=prev>0?live.Price-prev:0,p=prev>0?d/prev*100:0;
  bhChange.Text=(d>=0?"▲ +":"▼ −")+BNum(Math.Abs(d))+"  ("+BPctText(p)+")";bhChange.TextColor=BColor(p);
  long x0=0,x1=0;if(bourseRange==0)BSession(q,out x0,out x1);
  string f=ChartFile(q.Points,q.Times,prev,x0,x1,(int)bhChart.SizeWidth,(int)bhChart.SizeHeight,BHex(p),3,true,pDark?"#FFFFFF":"#000000");
  bhChart.ResourceUrl=f;bhInfo.Text=f==""?"Pas encore de cours aujourd’hui":"";
  if(q.Points.Count>1){bhHi.Text=BNum(q.Points.Max());bhLo.Text=BNum(q.Points.Min());}else bhHi.Text=bhLo.Text="";
  if(q.Times.Count>1){bhFrom.Text=BTime(x0>0?x0:q.Times[0],rid);bhTo.Text=BTime(x1>0?x1:q.Times[q.Times.Count-1],rid);}else bhFrom.Text=bhTo.Text="";
 }
 void BourseRange(int d){int r=Math.Max(0,Math.Min(bRangeIds.Length-1,bourseRange+d));if(r==bourseRange)return;bourseRange=r;BourseShow(bourseSym,true);}
 // ---- quote sheet: stays in the panel; ←/→ choose the period, Back returns to the list ----
 void OpenBourseDetail(string sym){
  var live=CachedMarkets()?.FirstOrDefault(x=>x.Symbol==sym);if(live==null)return;
  while(panelBody.ChildCount>0){var c=panelBody.GetChildAt(0);panelBody.Remove(c);c.Dispose();}
  panelItems.Clear();bourseRows.Clear();bourseOrder.Clear();bourseHero=null;bhInfo=null;ddChips.Clear();
  bourseDetail=sym;bourseSym=sym;detailShown="";detailRange=heroToDetail[Math.Max(0,Math.Min(5,bourseRange))];
  if(panelHint!=null)panelHint.Text="←/→ choisir la période · Retour à la liste";
  int w=panelW-80;
  ddName=PL(live.Name,40,104,w,46,32,pWhite);panelBody.Add(ddName);
  ddSub=PL("",42,148,w,24,16,pSoft);panelBody.Add(ddSub);
  ddPrice=PL("",40,176,420,74,60,pWhite);panelBody.Add(ddPrice);
  ddChange=PL("",40+w-360,184,360,32,24,pWhite);ddChange.HorizontalAlignment=HorizontalAlignment.End;panelBody.Add(ddChange);
  ddPeriod=PL("",40+w-360,218,360,24,16,pSoft);ddPeriod.HorizontalAlignment=HorizontalAlignment.End;panelBody.Add(ddPeriod);
  // periods
  string[] chips={"1J","5J","1M","3M","6M",DateTime.Now.Year.ToString(),"1A","5A","Max"};int chw=(w-8*8)/9;
  for(int i=0;i<chips.Length;i++){var it=new PanelItem{Kind="brange",Id=i.ToString(),Name=chips[i],Row=0,Col=i};
   it.Card=new View{Position2D=new Position2D(40+i*(chw+8),262),Size2D=new Size2D(chw,42),CornerRadius=new Vector4(21,21,21,21),BackgroundColor=pTile};
   var l=PL(chips[i],0,0,chw,42,17,pWhite);l.HorizontalAlignment=HorizontalAlignment.Center;it.Card.Add(l);
   panelBody.Add(it.Card);panelItems.Add(it);ddChips.Add(it.Card);}
  // chart with its value scale on the right and dates under it
  int cy=326,cw=w-86,ch=270;
  ddChart=new ImageView{Position2D=new Position2D(40,cy),Size2D=new Size2D(cw,ch)};panelBody.Add(ddChart);
  for(int k=0;k<4;k++){ddGrid[k]=PL("",40+cw+8,cy+3+(ch-8)*k/3-11,78,22,14,pSoft);panelBody.Add(ddGrid[k]);}
  for(int k=0;k<4;k++){int lx=k==0?40:k==3?40+cw-140:40+cw*k/3-70;ddX[k]=PL("",lx,cy+ch+6,140,22,14,pFaint);
   ddX[k].HorizontalAlignment=k==0?HorizontalAlignment.Begin:k==3?HorizontalAlignment.End:HorizontalAlignment.Center;panelBody.Add(ddX[k]);}
  ddInfo=PL("",40,cy,cw,ch,19,pSoft);ddInfo.HorizontalAlignment=HorizontalAlignment.Center;panelBody.Add(ddInfo);
  // key figures
  string[] names={"Ouverture","Clôture veille","Plus haut du jour","Plus bas du jour","Plus haut 52 sem.","Plus bas 52 sem.","Volume","Place"};
  int sw=(w-12)/2,sy=cy+ch+40;
  for(int i=0;i<8;i++){var c=new View{Position2D=new Position2D(40+(i%2)*(sw+12),sy+(i/2)*50),Size2D=new Size2D(sw,42),CornerRadius=new Vector4(14,14,14,14),BackgroundColor=pTile};
   c.Add(PL(names[i],16,0,sw/2,42,16,pSoft));ddStat[i]=PL("",sw/2,0,sw/2-16,42,18,pWhite);ddStat[i].HorizontalAlignment=HorizontalAlignment.End;c.Add(ddStat[i]);panelBody.Add(c);}
  // performance
  string[] perf={"1 semaine","1 mois","6 mois","1 an"};int pw=(w-3*10)/4,py=sy+4*50+8;
  for(int i=0;i<4;i++){var c=new View{Position2D=new Position2D(40+i*(pw+10),py),Size2D=new Size2D(pw,64),CornerRadius=new Vector4(16,16,16,16),BackgroundColor=pTile};
   var a=PL(perf[i],0,6,pw,22,14,pSoft);a.HorizontalAlignment=HorizontalAlignment.Center;c.Add(a);
   ddPerf[i]=PL("…",0,28,pw,30,21,pWhite);ddPerf[i].HorizontalAlignment=HorizontalAlignment.Center;c.Add(ddPerf[i]);panelBody.Add(c);}
  panelSel=detailRange;PaintPanel(); // focusing the period chip draws the sheet
 }
 void CloseBourseDetail(){
  string sym=bourseDetail;bourseDetail=null;ddChart=null;
  BuildPanelTab(false);
  int j=panelItems.FindIndex(x=>x.Kind=="quote"&&x.Id==sym);if(j>=0){panelSel=j;PaintPanel();}
 }
 void DetailShow(bool force){
  string sym=bourseDetail;if(sym==null||ddChart==null)return;
  string rid=dRangeIds[detailRange],key=sym+"|"+rid;if(!force&&key==detailShown)return;
  var live=CachedMarkets()?.FirstOrDefault(x=>x.Symbol==sym);if(live==null)return;
  detailShown=key;
  for(int i=0;i<ddChips.Count;i++){bool a=i==detailRange;ddChips[i].BackgroundColor=a?(pDark?new Color(1,1,1,.92f):pAccent):pTile;
   if(ddChips[i].GetChildAt(0) is TextLabel cl)cl.TextColor=a?(pDark?new Color(.07f,.08f,.12f,1):new Color(1,1,1,1)):pWhite;}
  ddPrice.Text=BPrice(sym,live.Price);
  ddSub.Text=string.Join(" · ",new[]{live.Exchange,live.Currency,BStatus(live)}.Where(x=>!string.IsNullOrEmpty(x)));
  ddPeriod.Text=rangePeriod[rid];
  Func<double,string> V=v=>v>0?BNum(v):"—";
  ddStat[0].Text=V(live.Open);ddStat[1].Text=V(live.Previous);ddStat[2].Text=V(live.DayHigh);ddStat[3].Text=V(live.DayLow);
  ddStat[4].Text=V(live.YearHigh);ddStat[5].Text=V(live.YearLow);ddStat[6].Text=BVol(live.Volume);ddStat[7].Text=live.Exchange!=""?live.Exchange:"—";
  // performance from a year of daily closes: the close just before each window against the live price
  var year=SeriesMemo(sym,"1y",out bool yStale);if(yStale&&!bourseFailedKeys.Contains(sym+"|1y"))BourseLoadSeries(sym,"1y");
  int[] days={7,30,182,365};
  for(int i=0;i<4;i++){
   if(year==null||year.Points.Count<2||year.Times.Count!=year.Points.Count){ddPerf[i].Text=bourseFailedKeys.Contains(sym+"|1y")?"—":"…";ddPerf[i].TextColor=pWhite;continue;}
   long cut=DateTimeOffset.UtcNow.AddDays(-days[i]).ToUnixTimeSeconds();int j=year.Times.FindIndex(t=>t>=cut);
   double b=j>0?year.Points[j-1]:year.Previous>0?year.Previous:year.Points[0];
   if(j<0||b<=0){ddPerf[i].Text="—";ddPerf[i].TextColor=pWhite;continue;}
   double pp=(live.Price-b)/b*100;ddPerf[i].Text=BPctText(pp);ddPerf[i].TextColor=BColor(pp);}
  var q=live;
  if(rid!="1d"){
   var memo=SeriesMemo(sym,rid,out bool stale);
   if(stale&&!bourseFailedKeys.Contains(key))BourseLoadSeries(sym,rid);
   if(memo==null){ddChart.ResourceUrl="";ddChange.Text="";foreach(var g in ddGrid)g.Text="";foreach(var x in ddX)x.Text="";
    ddInfo.Text=bourseFailedKeys.Contains(key)?"Historique indisponible pour l’instant":"Chargement…";return;}
   q=memo;
  }
  double prev=q.Previous,d=prev>0?live.Price-prev:0,p=prev>0?d/prev*100:0;
  ddChange.Text=(d>=0?"▲ +":"▼ −")+BNum(Math.Abs(d))+"  ("+BPctText(p)+")";ddChange.TextColor=BColor(p);
  long x0=0,x1=0;if(rid=="1d")BSession(q,out x0,out x1);
  string f=ChartFile(q.Points,q.Times,prev,x0,x1,(int)ddChart.SizeWidth,(int)ddChart.SizeHeight,BHex(p),3,true,pDark?"#FFFFFF":"#000000",3,out double lo,out double hi);
  ddChart.ResourceUrl=f;ddInfo.Text=f==""?"Pas encore de cours aujourd’hui":"";
  for(int k=0;k<4;k++)ddGrid[k].Text=f==""?"":BNum(hi-(hi-lo)*k/3);
  int n=q.Times.Count;
  for(int k=0;k<4;k++){
   if(f==""||n<2){ddX[k].Text="";continue;}
   long t=x1>x0&&x0>0?x0+(x1-x0)*k/3:q.Times[(int)Math.Round((n-1)*k/3.0)];
   ddX[k].Text=BTime(t,rid);}
 }
 void BourseLoadSeries(string sym,string rid){
  string key=sym+"|"+rid;if(!bourseLoadingKeys.Add(key))return;
  Task.Run(()=>{var q=FetchSeries(sym,rid);
   panelUi.Enqueue(()=>{bourseLoadingKeys.Remove(key);if(q==null)bourseFailedKeys.Add(key);else bourseFailedKeys.Remove(key);
    if(panelWin==null||panelTab!=tabBourse||panelLamp!=null)return;
    if(bourseDetail==sym)DetailShow(true);else if(bourseDetail==null&&bourseShown==sym+"|"+bRangeIds[bourseRange])BourseShow(sym,true);});});
 }
 // Fresh quotes every minute while the tab is open; rows, chart and sheet are updated in place.
 void BourseTick(){if(!bourseLoading&&MarketAge()>60&&(DateTime.UtcNow-bourseAsked).TotalSeconds>30)BourseRefresh();}
 void BourseRefresh(){
  if(bourseLoading)return;bourseLoading=true;bourseAsked=DateTime.UtcNow;
  Task.Run(()=>{List<MarketQuote> l=null;try{l=FetchMarkets();}catch{}
   panelUi.Enqueue(()=>{bourseLoading=false;bourseFailedKeys.Clear();
    if(panelWin==null||panelTab!=tabBourse||panelLamp!=null)return;
    if(bourseDetail!=null){DetailShow(true);return;}
    if(l==null||l.Count==0){if(bourseRows.Count==0&&bhInfo!=null)bhInfo.Text="Cours indisponibles pour l’instant.";return;}
    if(!l.Select(x=>x.Symbol).SequenceEqual(bourseOrder)){RebuildBourse();return;}
    PaintBourseRows(l);BourseShow(bourseSym,true);PruneDir(SharedDir("bourse-svg"),new HashSet<string>(),60);});});
 }
 void RebuildBourse(){
  bool onTab=panelSel<0||panelSel>=panelItems.Count||panelItems[panelSel].Kind!="quote";string sym=bourseSym;
  BuildPanelTab(onTab); // with focus off the tab row this first focuses the top quote, so the shown one is restored below
  if(!onTab){int j=panelItems.FindIndex(x=>x.Kind=="quote"&&x.Id==sym);if(j>=0){panelSel=j;PaintPanel();}}
 }
 // Weather icon drawn with shapes, like BelAir OS Home (emoji clouds vanish on light tiles, fog renders as a picture).
 static View WxIcon(int code,int x,int y,int size){
  float f=size/78f;var icon=new View{Position2D=new Position2D(x,y),Size2D=new Size2D(size,size)};
  void Sh(int sx,int sy,int w,int h,Color c,int r){int rr=Math.Max(1,(int)(r*f));icon.Add(new View{Position2D=new Position2D((int)(sx*f),(int)(sy*f)),Size2D=new Size2D(Math.Max(1,(int)(w*f)),Math.Max(1,(int)(h*f))),BackgroundColor=c,CornerRadius=new Vector4(rr,rr,rr,rr)});}
  if(code<0)return icon;
  var sun=new Color(.98f,.65f,.12f,1);bool fog=code==45||code==48;bool snow=code>=71&&code<=77||code==85||code==86;bool storm=code>=95;bool rain=code>=51&&code<=67||code>=80&&code<=82||storm;
  if(code<=2){Sh(35,13,25,25,sun,13);Sh(44,1,7,10,sun,4);Sh(44,41,7,10,sun,4);Sh(23,22,10,7,sun,4);Sh(62,22,10,7,sun,4);Sh(28,8,8,7,sun,4);Sh(58,8,8,7,sun,4);Sh(28,37,8,7,sun,4);Sh(58,37,8,7,sun,4);}
  if(code!=0){var cl=fog?new Color(.66f,.71f,.78f,1):new Color(.58f,.66f,.77f,1);Sh(17,28,26,23,cl,12);Sh(32,16,30,34,cl,15);Sh(50,29,20,20,cl,10);Sh(14,39,58,20,cl,10);}
  if(rain){var d=new Color(.25f,.61f,.89f,1);Sh(24,60,5,12,d,3);Sh(39,63,5,12,d,3);Sh(54,60,5,12,d,3);}
  if(snow){var fl=new Color(.35f,.68f,.9f,1);Sh(24,61,7,7,fl,4);Sh(41,64,7,7,fl,4);Sh(57,60,7,7,fl,4);}
  if(fog){var hz=new Color(.50f,.58f,.68f,1);Sh(18,62,43,4,hz,2);Sh(27,70,36,4,hz,2);}
  if(storm){Sh(45,44,9,12,sun,3);Sh(40,54,9,13,sun,3);}
  return icon;
 }
 static string FrenchDay(string iso){
  DateTime d;if(!DateTime.TryParse(iso,CultureInfo.InvariantCulture,DateTimeStyles.None,out d))return iso;
  string s=d.ToString("dddd d MMMM",CultureInfo.GetCultureInfo("fr-FR"));return char.ToUpper(s[0])+s.Substring(1);
 }
 void ClosePanel(){
  try{
   if(panelWin!=null){IntPtr hnd=NativeWindow(panelWin);if(hnd!=IntPtr.Zero)foreach(var k in panelKeys)ecore_wl2_window_keygrab_unset(hnd,k,0,0);panelWin.Hide();panelWin.Dispose();}
  }catch{}
  EndHold();panelShown=false;panelWin=null;panelBody=null;panelLamp=null;panelClock=null;panelDate=null;panelHint=null;bourseRows.Clear();bourseHero=null;bourseDetail=null;ddChart=null;panelTimer?.Stop();panelTimer=null;panelItems.Clear();
  if(panelHeld){panelHeld=false;haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}
  if(!prResizing){prView=null;panelW=panelSmallW;}
  Tlog("panel closed");
  var t=new Tizen.NUI.Timer(1500);t.Tick+=(o,e)=>{if(panelWin==null)TrimMemory();return false;};t.Start();
 }
 void PaintPanel(){
  for(int i=0;i<panelItems.Count;i++){var it=panelItems[i];bool f=i==panelSel;
   it.Card.BorderlineWidth=f?3:0;it.Card.BorderlineColor=pFocus;
   if(it.Compact){it.Card.BackgroundColor=f?(pDark?new Color(1,1,1,.14f):new Color(0,0,0,.06f)):new Color(0,0,0,0);it.Card.Scale=new Vector3(1,1,1);continue;}
   it.Card.Scale=f?new Vector3(1.05f,1.05f,1):new Vector3(1,1,1);if(f)it.Card.RaiseToTop();}
  if(panelTab==tabBourse&&panelLamp==null&&panelSel>=0&&panelSel<panelItems.Count){var fi=panelItems[panelSel];
   if(fi.Kind=="quote")BourseShow(fi.Id,false);else if(fi.Kind=="brange"&&bourseDetail!=null){detailRange=int.Parse(fi.Id);DetailShow(false);}}
 }
 // OK on a room row: a short press opens the device's sheet, a long press (over 0.5 s) switches it directly.
 Tizen.NUI.Timer panelHold;PanelItem holdItem;bool holdFired;
 void EndHold(){panelHold?.Stop();panelHold=null;holdItem=null;holdFired=false;}
 List<PanelItem> RoomDevices(string room){return panelItems.Where(x=>x.Compact&&(x.Kind=="light"||x.Kind=="switch")&&RoomOf(x.Name,x.Id)==room).ToList();}
 void PaintRoomHeaders(){
  foreach(var h in panelItems.Where(x=>x.Kind=="room")){var devs=RoomDevices(h.Id);bool anyOn=devs.Any(d=>d.Dot!=null&&d.State!=null&&d.State.Text!="Éteinte"&&d.State.Text!="…"&&d.State.Text!="Hors ligne");
   h.State.Text=anyOn?"Tout éteindre":"Tout allumer";h.State.TextColor=anyOn?new Color(1f,.80f,.45f,1):pSoft;}
 }
 void RoomToggle(PanelItem h){
  var devs=RoomDevices(h.Id);bool anyOn=h.State!=null&&h.State.Text=="Tout éteindre";string svc=anyOn?"turn_off":"turn_on";
  var calls=devs.Where(d=>HaActionAllowed(d.Kind,svc,d.Id)).Select(d=>new[]{d.Kind,d.Id}).ToList();
  var a=new Animation(220);a.AnimateTo(h.Card,"Scale",new Vector3(.96f,.96f,1));a.Finished+=(o,e)=>{if(panelWin!=null)PaintPanel();};a.Play();
  h.State.Text=anyOn?"Extinction…":"Allumage…";
  Task.Run(()=>{foreach(var c in calls)HaPost("/api/services/"+c[0]+"/"+svc,"{\"entity_id\":\""+c[1]+"\"}");Tlog("panel room "+h.Id+" "+svc+" "+calls.Count);System.Threading.Thread.Sleep(700);panelUi.Enqueue(()=>{if(panelWin!=null&&panelTab==0&&panelLamp==null)RefreshPanelStates();});});
 }
 // "Tamisé": every lamp of the living room and the kitchen at its minimum, the orange lamp off.
 void DimScene(PanelItem it){
  var lamps=panelItems.Where(x=>x.Compact&&x.Kind=="light"&&(RoomOf(x.Name,x.Id)=="Salon"||RoomOf(x.Name,x.Id)=="Cuisine")).Select(x=>x.Id).ToList();
  var orange=panelItems.Where(x=>x.Compact&&(x.Kind=="switch"||x.Kind=="light")&&x.Label!=null&&x.Label.Text.ToLowerInvariant().Contains("orange")).Select(x=>new[]{x.Kind,x.Id}).ToList();
  var a=new Animation(220);a.AnimateTo(it.Card,"Scale",new Vector3(.95f,.95f,1));a.Finished+=(o,e)=>{if(panelWin!=null)PaintPanel();};a.Play();
  Task.Run(()=>{
   foreach(var o in orange)if(HaActionAllowed(o[0],"turn_off",o[1]))HaPost("/api/services/"+o[0]+"/turn_off","{\"entity_id\":\""+o[1]+"\"}");
   foreach(var id in lamps)if(!orange.Any(o=>o[1]==id)&&HaActionAllowed("light","turn_on",id))HaPost("/api/services/light/turn_on","{\"entity_id\":\""+id+"\",\"brightness_pct\":1}");
   Tlog("panel dim lamps="+lamps.Count+" orange="+orange.Count);System.Threading.Thread.Sleep(800);panelUi.Enqueue(()=>{if(panelWin!=null&&panelTab==0&&panelLamp==null)RefreshPanelStates();});});
 }
 void QuickToggle(PanelItem it){
  string domain=it.Kind,service;
  if(it.Kind=="cover"){bool closed=it.State!=null&&it.State.Text=="Fermé";service=closed?"open_cover":"close_cover";}else service="toggle";
  if(!HaActionAllowed(domain,service,it.Id))return;
  var a=new Animation(260);a.AnimateTo(it.Card,"Scale",new Vector3(1.06f,1.06f,1));var b=new Animation(220);b.AnimateTo(it.Card,"Scale",new Vector3(1,1,1));a.Finished+=(o,e)=>{try{b.Play();}catch{}};a.Play();
  if(it.State!=null&&it.Kind!="cover")it.State.Text="…";
  string id=it.Id;
  Task.Run(()=>{bool ok=HaPost("/api/services/"+domain+"/"+service,"{\"entity_id\":\""+id+"\"}");Tlog("panel hold "+domain+"."+service+" "+id+" "+ok);System.Threading.Thread.Sleep(600);panelUi.Enqueue(()=>{if(panelWin!=null&&panelTab==0&&panelLamp==null)RefreshPanelStates();});});
 }
 void OnPanelKey(object o,Window.KeyEventArgs e){
  if(e.Key==null||panelWin==null)return;
  string k=e.Key.KeyPressedName;
  if(e.Key.State==Key.StateType.Up){
   if((k=="Return"||k=="KP_Enter")&&holdItem!=null){var it=holdItem;bool fired=holdFired;EndHold();
    if(!fired){if(it.Kind=="light")OpenLampSheet(it);else if(it.Kind=="cover")OpenCoverSheet(it);else PanelAction(it);}}
   return;
  }
  if(e.Key.State!=Key.StateType.Down)return;
  panelLastKey=DateTime.UtcNow;
  if((k=="Return"||k=="KP_Enter")&&holdItem!=null)return; // key repeat while held
  if(panelTab==tabRecipes&&RecipesPanelKey(k))return;
  if(k=="XF86Back"||k=="XF86Exit"){if(bourseDetail!=null)CloseBourseDetail();else if(panelLamp!=null)CloseLampSheet();else ClosePanel();return;}
  if(panelItems.Count==0)return;var cur=panelItems[Math.Max(0,Math.Min(panelSel,panelItems.Count-1))];
  if(cur.Kind=="tab"&&panelLamp==null&&(k=="Left"||k=="Right")){int t=panelTab+(k=="Left"?-1:1);if(t>=0&&t<panelTabs.Length){panelTab=t;BuildPanelTab(true);}return;}
  if(cur.Kind.StartsWith("slider:")&&(k=="Left"||k=="Right")){PanelSlider(cur,k=="Left"?-1:1);return;}
  if(cur.Kind=="quote"&&(k=="Left"||k=="Right")){BourseRange(k=="Left"?-1:1);return;}
  if(cur.Kind=="quote"&&(k=="Return"||k=="KP_Enter")){OpenBourseDetail(cur.Id);return;}
  if(cur.Kind=="brange"&&(k=="Return"||k=="KP_Enter"))return;
  if(cur.Y>=0&&(k=="Up"||k=="Down"||k=="Left"||k=="Right")){
   PanelItem best=null;
   if(k=="Up"||k=="Down"){bool up=k=="Up";
    if(cur.Col>=10){if(up){int t=panelItems.FindIndex(x=>x.Kind=="tab"&&x.Col==panelTab);if(t>=0){panelSel=t;PaintPanel();}return;}
     int c0=(cur.Col-10)<(panelItems.Count(x=>x.Col>=10)+1)/2?0:1;best=panelItems.Where(x=>x.Y>=0&&x.Col==c0).OrderBy(x=>x.Y).FirstOrDefault();}
    else{best=panelItems.Where(x=>x.Y>=0&&x.Col==cur.Col&&(up?x.Y<cur.Y:x.Y>cur.Y)).OrderBy(x=>Math.Abs(x.Y-cur.Y)).FirstOrDefault();
     if(best==null&&up){var sc=panelItems.Where(x=>x.Col>=10).ToList();if(sc.Count>0)best=cur.Col==0?sc.First():sc.Last();else{int t=panelItems.FindIndex(x=>x.Kind=="tab"&&x.Col==panelTab);if(t>=0){panelSel=t;PaintPanel();}return;}}}}
   else{int c=cur.Col+(k=="Left"?-1:1);best=panelItems.Where(x=>x.Y>=0&&x.Col==c).OrderBy(x=>Math.Abs(x.Y-cur.Y)).FirstOrDefault();}
   if(best!=null){panelSel=panelItems.IndexOf(best);PaintPanel();}return;
  }
  if(cur.Kind=="tab"&&k=="Down"&&panelTab==tabBourse){int j=panelItems.FindIndex(x=>x.Kind=="quote"&&x.Id==bourseSym);if(j>=0){panelSel=j;PaintPanel();return;}}
  if(cur.Kind=="tab"&&k=="Down"&&panelTab==0&&panelLamp==null){var first=panelItems.Where(x=>x.Y>=0).OrderBy(x=>x.Y).ThenBy(x=>x.Col).FirstOrDefault();if(first!=null){panelSel=panelItems.IndexOf(first);PaintPanel();}return;}
  if(k=="Left"||k=="Right"){int d=k=="Left"?-1:1;int j=panelItems.FindIndex(x=>x.Row==cur.Row&&x.Col==cur.Col+d);if(j>=0){panelSel=j;PaintPanel();}return;}
  if(k=="Up"||k=="Down"){int r=cur.Row+(k=="Up"?-1:1);var rowItems=panelItems.Where(x=>x.Row==r).ToList();
   if(rowItems.Count>0){var t=r==-1?rowItems.First(x=>x.Col==panelTab):rowItems.OrderBy(x=>Math.Abs(x.Col-cur.Col)).First();panelSel=panelItems.IndexOf(t);PaintPanel();}return;}
  if((k=="Return"||k=="KP_Enter")&&cur.Kind=="room"){RoomToggle(cur);return;}
  if((k=="Return"||k=="KP_Enter")&&cur.Kind=="dim"){DimScene(cur);return;}
  if((k=="Return"||k=="KP_Enter")&&cur.Compact&&panelLamp==null&&(cur.Kind=="light"||cur.Kind=="switch"||cur.Kind=="cover")){
   holdItem=cur;holdFired=false;panelHold?.Stop();panelHold=new Tizen.NUI.Timer(550);
   panelHold.Tick+=(o2,e2)=>{if(holdItem!=null&&!holdFired){holdFired=true;QuickToggle(holdItem);}return false;};panelHold.Start();return;
  }
  if((k=="Return"||k=="KP_Enter")&&cur.Kind!="tab"){if(cur.Kind.StartsWith("lamp:"))LampAction(cur);else if(cur.Kind.StartsWith("cover:"))CoverAction(cur);else if(cur.Kind=="cover")OpenCoverSheet(cur);else if(cur.Kind=="light")OpenLampSheet(cur);else if(cur.Kind.Contains(":"))PanelSetting(cur);else PanelAction(cur);}
 }
 void PanelAction(PanelItem it){
  string domain=it.Kind,service=it.Kind=="scene"?"turn_on":it.Kind=="cover"?(it.State!=null&&it.State.Text=="Ouvert"?"close_cover":"open_cover"):"toggle";
  if(!HaActionAllowed(domain,service,it.Id)){Tlog("panel refused "+domain+"."+service);return;}
  var card=it.Card;var a=new Animation(220);a.AnimateTo(card,"Scale",new Vector3(.96f,.96f,1));a.Finished+=(o,e)=>{if(panelWin!=null)PaintPanel();};a.Play();
  string id=it.Id;
  Task.Run(()=>{bool ok=HaPost("/api/services/"+domain+"/"+service,"{\"entity_id\":\""+id+"\"}");Tlog("panel "+domain+"."+service+" "+id+" "+ok);System.Threading.Thread.Sleep(700);panelUi.Enqueue(()=>{if(panelWin!=null&&panelTab==0)RefreshPanelStates();});});
 }
 void RefreshPanelStates(){
  var items=panelItems.Where(x=>x.Kind=="light"||x.Kind=="switch"||x.Kind=="cover").ToList();
  Task.Run(()=>{foreach(var it in items){try{string json=HaGet("/api/states/"+it.Id);if(json==null)continue;
   using(var doc=JsonDocument.Parse(json)){string st=Str(doc.RootElement,"state");int pos=-1,bri=-1;
    if(doc.RootElement.TryGetProperty("attributes",out var at)){
     if(at.TryGetProperty("current_position",out var cp)&&cp.ValueKind==JsonValueKind.Number)pos=cp.GetInt32();
     if(at.TryGetProperty("brightness",out var b)&&b.ValueKind==JsonValueKind.Number)bri=(int)Math.Round(b.GetDouble()*100/255);}
    var target=it;panelUi.Enqueue(()=>{if(panelWin==null||!panelItems.Contains(target))return;PaintTile(target,st,pos,bri);PaintRoomHeaders();});}
  }catch{}}});
 }
 // Maison-page look: a lit lamp is a warm tile with dark text; a shutter fills with its opening.
 void PaintTile(PanelItem it,string st,int pos,int bri){
  if(it.Compact){
   if(it.Kind=="cover"){if(pos<0)pos=st=="open"?100:st=="closed"?0:-1;it.State.Text=pos<0?st:pos>=98?"Ouvert":pos<=2?"Fermé":pos+" %";
    it.State.TextColor=pos<=2?new Color(1f,.70f,.70f,1):pos>=98?new Color(.62f,.95f,.74f,1):new Color(1f,.86f,.5f,1);return;}
   bool lit=st=="on";it.State.Text=lit?(bri>=0?bri+" %":"Allumée"):st=="off"?"Éteinte":st=="unavailable"?"Hors ligne":st;
   it.State.TextColor=lit?new Color(1f,.80f,.45f,1):pSoft;if(it.Dot!=null)it.Dot.BackgroundColor=lit?new Color(1f,.72f,.28f,1):new Color(1,1,1,.22f);return;
  }
  if(it.Kind=="cover"){
   if(pos<0)pos=st=="open"?100:st=="closed"?0:-1;
   it.State.Text=pos<0?st:pos>=98?"Ouvert":pos<=2?"Fermé":pos+" %";
   if(it.Dot!=null){it.Dot.SizeWidth=it.Card.SizeWidth*Math.Max(0,pos)/100f;it.Dot.BackgroundColor=pos<=2?new Color(1f,.64f,.64f,.22f):pos>=98?new Color(.56f,.94f,.70f,.22f):new Color(1f,.84f,.44f,.26f);}
   it.State.TextColor=pos<=2?new Color(1f,.70f,.70f,1):pos>=98?new Color(.62f,.95f,.74f,1):new Color(1f,.86f,.5f,1);
   return;
  }
  bool on=st=="on";
  it.Card.BackgroundColor=on?new Color(1f,.88f,.66f,.96f):pTile;
  var ink=new Color(.12f,.10f,.08f,1);
  if(it.Label!=null)it.Label.TextColor=on?ink:pWhite;
  it.State.TextColor=on?new Color(.30f,.24f,.16f,1):pSoft;
  it.State.Text=on?(bri>=0?bri+" %":"Allumée"):st=="off"?"Éteinte":st;
  if(it.Dot!=null)it.Dot.BackgroundColor=on?new Color(1f,.70f,.25f,1):new Color(1,1,1,.18f);
 }
 // ---- Lamp sheet in the panel: on/off, intensity, whites, colours and the lamp's own scenes (HA effect_list) ----
 PanelItem panelLamp;int lampFxOffset;string lampSync;
 static readonly int[] lampBri={10,25,50,75,100};
 static readonly string[][] lampWhites={new[]{"2700","Chaud"},new[]{"4000","Neutre"},new[]{"6500","Froid"}};
 static readonly string[][] lampColors={new[]{"255,40,30","Rouge"},new[]{"255,130,20","Orange"},new[]{"255,210,40","Jaune"},new[]{"40,220,80","Vert"},new[]{"30,210,230","Cyan"},new[]{"40,90,255","Bleu"},new[]{"150,60,255","Violet"},new[]{"255,80,190","Rose"}};
 void OpenLampSheet(PanelItem lamp,int fxOffset=0){
  panelLamp=lamp;lampFxOffset=fxOffset;
  while(panelBody.ChildCount>0){var c=panelBody.GetChildAt(0);panelBody.Remove(c);c.Dispose();}
  panelItems.Clear();
  panelBody.Add(PL(lamp.Name,40,112,panelW-80,44,30,pWhite));
  var info=PL("Chargement…",40,156,panelW-80,30,19,pSoft);panelBody.Add(info);
  string id=lamp.Id;
  Task.Run(()=>{string json=HaGet("/api/states/"+id);string dv=HaGet("/api/states/switch."+id.Substring(id.IndexOf('.')+1)+"_dreamview");
   panelUi.Enqueue(()=>{if(panelWin==null||panelLamp!=lamp)return;lampSync=dv;BuildLampSheet(lamp,json,info);});});
 }
 static readonly string[] sheetColorNames={"Blanc chaud","Blanc neutre","Blanc froid","Rouge","Orange","Jaune","Vert","Cyan","Bleu","Violet","Rose"};
 static readonly string[] sheetColorHex={"#FFC27A","#FFE7C4","#E4EEFF","#FF2D2D","#FF8A00","#FFD500","#2EE65C","#00D9E8","#2F6BFF","#9B3DFF","#FF4FB8"};
 static readonly int[] sheetWhiteK={2700,4000,6500};
 static string HexRgb(string hex){int v=Convert.ToInt32(hex.TrimStart('#'),16);return ((v>>16)&255)+","+((v>>8)&255)+","+(v&255);}
 void BuildLampSheet(PanelItem lamp,string json,TextLabel info){
  string st="";int bri=-1;var modes=new HashSet<string>();var fx=new List<string>();
  try{using(var doc=JsonDocument.Parse(json??"{}")){var r=doc.RootElement;st=Str(r,"state");
   if(r.TryGetProperty("attributes",out var at)){
    if(at.TryGetProperty("brightness",out var b)&&b.ValueKind==JsonValueKind.Number)bri=(int)Math.Round(b.GetDouble()*100/255);
    if(at.TryGetProperty("supported_color_modes",out var sm)&&sm.ValueKind==JsonValueKind.Array)foreach(var m in sm.EnumerateArray())modes.Add(m.GetString()??"");
    if(at.TryGetProperty("effect_list",out var el)&&el.ValueKind==JsonValueKind.Array)foreach(var e in el.EnumerateArray()){var s=e.GetString();if(!string.IsNullOrEmpty(s))fx.Add(s);}}}}catch{}
  info.Text=(st=="on"?"Allumée":st=="off"?"Éteinte":st)+(bri>=0&&st=="on"?" · "+bri+" %":"");
  bool dim=modes.Count>0&&!(modes.Count==1&&modes.Contains("onoff"));
  bool ct=modes.Contains("color_temp"),rgb=modes.Overlaps(new[]{"hs","rgb","rgbw","rgbww","xy"});
  int y=204,row=0;
  void Header(string t){panelBody.Add(PL(t,42,y,600,26,17,pFaint));y+=32;}
  void Chip(string kind,string label,int col,int cols,int h,bool on){int cw=(panelW-80-(cols-1)*12)/cols;
   var it=new PanelItem{Kind=kind,Name=label,Row=row,Col=col};it.Card=new View{Position2D=new Position2D(40+col*(cw+12),y),Size2D=new Size2D(cw,h),CornerRadius=new Vector4(18,18,18,18),BackgroundColor=on?new Color(1f,.88f,.66f,.96f):pTile};
   var l=PL(label,8,0,cw-16,h,label.Length>16?15:18,on?new Color(.12f,.10f,.08f,1):pWhite);l.HorizontalAlignment=HorizontalAlignment.Center;it.Card.Add(l);panelBody.Add(it.Card);panelItems.Add(it);}
  // brightness row like the Maison page: Éteindre, then 10…100 %
  Header("ALLUMAGE ET LUMINOSITÉ");
  if(dim){Chip("lamp:toggle",st=="on"?"Éteindre":"Allumer",0,6,56,false);for(int i=0;i<lampBri.Length;i++)Chip("lamp:bri:"+lampBri[i],lampBri[i]+" %",i+1,6,56,st=="on"&&Math.Abs(bri-lampBri[i])<=3);}
  else Chip("lamp:toggle",st=="on"?"Éteindre":"Allumer",0,1,56,st=="on");
  y+=56+20;row++;
  if(!string.IsNullOrEmpty(lampSync)){string sst="";try{using(var dd=JsonDocument.Parse(lampSync))sst=Str(dd.RootElement,"state");}catch{}
   if(sst=="on"||sst=="off"){Header("SYNCHRO AVEC LA TV");Chip("lamp:sw:switch."+lamp.Id.Substring(lamp.Id.IndexOf('.')+1)+"_dreamview",sst=="on"?"Synchro avec l’écran · activée":"Synchroniser avec l’écran",0,1,56,sst=="on");y+=56+20;row++;}}
  if(ct||rgb){Header("COULEURS ET BLANCS");int per=6,d=60,cw=(panelW-80)/per;
   int n=rgb?sheetColorNames.Length:3;
   for(int i=0;i<n;i++){if(i>0&&i%per==0){y+=d+40;row++;}int col=i%per;
    string kind=i<3&&ct?"lamp:ct:"+sheetWhiteK[i]:"lamp:rgb:"+HexRgb(sheetColorHex[i]);
    var it=new PanelItem{Kind=kind,Name=sheetColorNames[i],Row=row,Col=col};
    it.Card=new View{Position2D=new Position2D(40+col*cw+(cw-d)/2,y),Size2D=new Size2D(d,d),CornerRadius=new Vector4(d/2f,d/2f,d/2f,d/2f),BackgroundColor=new Color(sheetColorHex[i])};
    var nl=PL(sheetColorNames[i],40+col*cw,y+d+4,cw,26,14,pSoft);nl.HorizontalAlignment=HorizontalAlignment.Center;panelBody.Add(nl);
    panelBody.Add(it.Card);panelItems.Add(it);}
   y+=d+44;row++;}
  if(fx.Count>0){int room=(panelH-70-(y+32))/60;bool paged=fx.Count>room*2;int per=paged?Math.Max(2,(room-1)*2):Math.Max(2,room*2);Header("SCÈNES"+(paged?" · "+(lampFxOffset+1)+"–"+Math.Min(fx.Count,lampFxOffset+per)+" sur "+fx.Count:""));
   var page=fx.Skip(lampFxOffset).Take(per).ToList();
   for(int i=0;i<page.Count;i++){if(i>0&&i%2==0){y+=50+10;row++;}Chip("lamp:fx:"+page[i],page[i],i%2,2,50,false);}
   if(paged){y+=50+10;row++;Chip("lamp:more:"+(lampFxOffset+per>=fx.Count?0:lampFxOffset+per),lampFxOffset+per>=fx.Count?"Revenir au début":"Scènes suivantes →",0,1,50,false);}}
  panelSel=0;PaintPanel();
 }
 // Shutter sheet, as on the Maison page: closed, 25/50/75 %, open, and stop.
 void OpenCoverSheet(PanelItem cover){
  panelLamp=cover;
  while(panelBody.ChildCount>0){var c=panelBody.GetChildAt(0);panelBody.Remove(c);c.Dispose();}
  panelItems.Clear();
  panelBody.Add(PL(cover.Name,40,112,panelW-80,44,30,pWhite));
  var info=PL(cover.State?.Text??"",40,156,panelW-80,30,19,pSoft);panelBody.Add(info);
  int y=208;
  string[][] pos={new[]{"0","Fermé"},new[]{"25","25 %"},new[]{"50","50 %"},new[]{"75","75 %"},new[]{"100","Ouvert"}};
  int cw=(panelW-80-4*12)/5;
  for(int i=0;i<pos.Length;i++){var it=new PanelItem{Kind="cover:pos:"+pos[i][0],Name=pos[i][1],Row=0,Col=i};
   int h=220;it.Card=new View{Position2D=new Position2D(40+i*(cw+12),y),Size2D=new Size2D(cw,h),CornerRadius=new Vector4(20,20,20,20),BackgroundColor=pTile,ClippingMode=ClippingModeType.ClipChildren};
   int p=int.Parse(pos[i][0]);var fill=new View{Position2D=new Position2D(0,h-(int)(h*p/100f)),Size2D=new Size2D(cw,(int)(h*p/100f)),BackgroundColor=p<=0?new Color(1f,.64f,.64f,.18f):p>=100?new Color(.56f,.94f,.70f,.25f):new Color(1f,.84f,.44f,.22f)};it.Card.Add(fill);
   var l=PL(pos[i][1],0,h-44,cw,36,20,pWhite);l.HorizontalAlignment=HorizontalAlignment.Center;it.Card.Add(l);
   panelBody.Add(it.Card);panelItems.Add(it);}
  var stop=new PanelItem{Kind="cover:stop",Name="Stop",Row=1,Col=0};
  stop.Card=new View{Position2D=new Position2D(40,y+240),Size2D=new Size2D(panelW-80,56),CornerRadius=new Vector4(18,18,18,18),BackgroundColor=pTile};
  var sl=PL("■  Arrêter",0,0,panelW-80,56,19,pWhite);sl.HorizontalAlignment=HorizontalAlignment.Center;stop.Card.Add(sl);panelBody.Add(stop.Card);panelItems.Add(stop);
  panelSel=Math.Max(0,panelItems.FindIndex(x=>x.Kind=="cover:pos:50"));PaintPanel();
 }
 void CoverAction(PanelItem it){
  if(panelLamp==null)return;string id=panelLamp.Id,service,extra="";
  if(it.Kind=="cover:stop")service="stop_cover";else{service="set_cover_position";extra=",\"position\":"+it.Kind.Substring(10);}
  if(!HaActionAllowed("cover",service,id))return;
  var a=new Animation(200);a.AnimateTo(it.Card,"Scale",new Vector3(.95f,.95f,1));a.Finished+=(o,e)=>{if(panelWin!=null)PaintPanel();};a.Play();
  Task.Run(()=>{bool ok=HaPost("/api/services/cover/"+service,"{\"entity_id\":\""+id+"\""+extra+"}");Tlog("panel cover "+service+" "+id+extra+" "+ok);});
 }
 void CloseLampSheet(){var name=panelLamp?.Id;panelTab=0;BuildPanelTab(false);int j=panelItems.FindIndex(x=>x.Id==name);if(j>=0){panelSel=j;PaintPanel();}}
 void LampAction(PanelItem it){
  if(panelLamp==null)return;string id=panelLamp.Id,k=it.Kind;
  if(k.StartsWith("lamp:more:")){int off;int.TryParse(k.Substring(10),out off);OpenLampSheet(panelLamp,off);return;}
  string service="turn_on",extra="";
  if(k.StartsWith("lamp:sw:")){string sw=k.Substring(8);if(!HaActionAllowed("switch","toggle",sw))return;var lamp0=panelLamp;int off0=lampFxOffset;
   Task.Run(()=>{bool ok=HaPost("/api/services/switch/toggle","{\"entity_id\":\""+sw+"\"}");Tlog("panel sync "+sw+" "+ok);System.Threading.Thread.Sleep(900);panelUi.Enqueue(()=>{if(panelWin!=null&&panelLamp==lamp0)OpenLampSheet(lamp0,off0);});});return;}
  if(k=="lamp:toggle")service="toggle";
  else if(k.StartsWith("lamp:bri:"))extra=",\"brightness_pct\":"+k.Substring(9);
  else if(k.StartsWith("lamp:ct:"))extra=",\"color_temp_kelvin\":"+k.Substring(8);
  else if(k.StartsWith("lamp:rgb:"))extra=",\"rgb_color\":["+k.Substring(9)+"]";
  else if(k.StartsWith("lamp:fx:"))extra=",\"effect\":"+JsonSerializer.Serialize(k.Substring(8));
  if(!HaActionAllowed("light",service,id))return;
  var a=new Animation(200);a.AnimateTo(it.Card,"Scale",new Vector3(.95f,.95f,1));a.Finished+=(o,e)=>{if(panelWin!=null)PaintPanel();};a.Play();
  var lamp=panelLamp;int off2=lampFxOffset;
  Task.Run(()=>{bool ok=HaPost("/api/services/light/"+service,"{\"entity_id\":\""+id+"\""+extra+"}");Tlog("panel lamp "+service+" "+id+extra+" "+ok);System.Threading.Thread.Sleep(600);
   panelUi.Enqueue(()=>{if(panelWin!=null&&panelLamp==lamp){int sel=panelSel;OpenLampSheet(lamp,off2);}});});
 }
 // ---- Réglages tab of the panel (the Control Center, merged): sliders, toggles and shortcuts into BelAir OS pages ----
 [DllImport("libcapi-media-sound-manager-tv.so.0")] static extern int sound_manager_get_master_volume(out int value);
 [DllImport("libcapi-media-sound-manager-tv.so.0")] static extern int sound_manager_set_master_volume(int value);
 [DllImport("libcapi-media-sound-manager-tv.so.0")] static extern int sound_manager_get_master_mute(out int value);
 [DllImport("libcapi-media-sound-manager-tv.so.0")] static extern int sound_manager_set_master_mute(int value);
 [DllImport("libsettings-api.so")] static extern bool CSharpGetItemValue(string id,out string name,out string value);
 [DllImport("libsettings-api.so")] static extern bool CSharpSetItemValue(string id,string value);
 [DllImport("libsettings-api.so")] static extern bool CSharpGetItemMinMaxStepValue(string id,out double min,out double max,out double step);
 static string[] SettingRead(string id){try{string n,v;if(CSharpGetItemValue(id,out n,out v))return new[]{n??"",v??""};}catch{}return new[]{"",""};}
 static readonly string[][] panelSettings={
  new[]{"slider:volume","Volume"},new[]{"slider:brightness","Luminosité"},
  new[]{"toggle:mute","Son"},new[]{"toggle:game","Mode Jeu"},
  new[]{"cycle:sleep","Minuterie"},new[]{"open:picture","Mode d’image"},
  new[]{"open:ambient","Écran de veille"},new[]{"open:config","Configuration"},
  new[]{"open:settings","Réglages"},new[]{"open:system","Système"},
  new[]{"open:tvsettings","Paramètres TV"},new[]{"open:home","BelAir OS"}};
 void BuildSettingsTab(){
  int y=112,row=0,cw=(panelW-80-14)/2;
  for(int i=0;i<panelSettings.Length;i++){
   string kind=panelSettings[i][0],name=panelSettings[i][1];bool slider=kind.StartsWith("slider:");
   int col=slider?0:(i-2)%2;if(!slider&&col==0&&i>2){y+=82;row++;}
   if(slider&&i>0){y+=96;row++;}
   if(!slider&&i==2){y+=96;row++;}
   var it=new PanelItem{Kind=kind,Name=name,Row=row,Col=col};
   int x=slider?40:40+col*(cw+14),w=slider?panelW-80:cw,h=slider?84:70;
   it.Card=new View{Position2D=new Position2D(x,y),Size2D=new Size2D(w,h),CornerRadius=new Vector4(22,22,22,22),BackgroundColor=pTile};
   it.Card.Add(PL(name,20,slider?6:4,w/2,36,21,pWhite));
   it.State=PL("",slider?w-160:20,slider?6:34,slider?140:w-40,slider?36:30,slider?21:17,pSoft);if(slider)it.State.HorizontalAlignment=HorizontalAlignment.End;it.Card.Add(it.State);
   if(slider){var track=new View{Position2D=new Position2D(20,52),Size2D=new Size2D(w-40,12),CornerRadius=new Vector4(6,6,6,6),BackgroundColor=new Color(1,1,1,.16f)};it.Card.Add(track);
    it.Dot=new View{Size2D=new Size2D(12,12),CornerRadius=new Vector4(6,6,6,6),BackgroundColor=pAccent};track.Add(it.Dot);}
   panelBody.Add(it.Card);panelItems.Add(it);
  }
  RefreshSettingsTab();
 }
 void RefreshSettingsTab(){
  foreach(var it in panelItems){
   if(it.State==null)continue;
   switch(it.Kind){
    case "slider:volume":{int v;bool ok=sound_manager_get_master_volume(out v)==0;it.State.Text=ok?v.ToString():"—";SetPanelFill(it,ok?v/100f:0);break;}
    case "slider:brightness":{var s=SettingRead("brightness");double n,lo=0,hi=50,st;try{CSharpGetItemMinMaxStepValue("brightness",out lo,out hi,out st);}catch{}if(hi<=lo){lo=0;hi=50;}
     it.State.Text=s[0]!=""?s[0]:s[1];SetPanelFill(it,double.TryParse(s[1],NumberStyles.Float,CultureInfo.InvariantCulture,out n)?(float)((n-lo)/(hi-lo)):0);break;}
    case "toggle:mute":{int m;it.State.Text=sound_manager_get_master_mute(out m)==0?(m==1?"Muet":"Activé"):"—";it.Card.BackgroundColor=m==1?WithA(pAccent,.92f):pTile;break;}
    case "toggle:game":{var s=SettingRead("game-mode");it.State.Text=s[0];it.Card.BackgroundColor=s[1]=="1"?WithA(pAccent,.92f):pTile;break;}
    case "cycle:sleep":{var s=SettingRead("sleeptimer");it.State.Text=s[0];break;}
    case "open:picture":{var s=SettingRead("picturemode");it.State.Text=s[0];break;}
    default:it.State.Text=it.Kind=="open:tvsettings"?"Samsung":it.Kind=="open:home"?"Accueil":"Ouvrir";break;
   }
  }
 }
 static void SetPanelFill(PanelItem it,float f){if(it.Dot==null)return;var track=it.Dot.GetParent() as View;float w=track!=null?track.SizeWidth:600;it.Dot.SizeWidth=Math.Max(12,w*Math.Max(0,Math.Min(1,f)));}
 void PanelSlider(PanelItem it,int d){
  if(it.Kind=="slider:volume"){int v;if(sound_manager_get_master_volume(out v)==0)sound_manager_set_master_volume(Math.Max(0,Math.Min(100,v+d)));}
  else{var s=SettingRead("brightness");double n;if(double.TryParse(s[1],NumberStyles.Float,CultureInfo.InvariantCulture,out n)){double lo=0,hi=50,st;try{CSharpGetItemMinMaxStepValue("brightness",out lo,out hi,out st);}catch{}if(hi<=lo){lo=0;hi=50;}
   double next=Math.Max(lo,Math.Min(hi,(Math.Round(n/5)+d)*5));try{CSharpSetItemValue("brightness",next.ToString(CultureInfo.InvariantCulture));}catch{}}}
  RefreshSettingsTab();
 }
 void PanelSetting(PanelItem it){
  switch(it.Kind){
   case "toggle:mute":{int m;if(sound_manager_get_master_mute(out m)==0)sound_manager_set_master_mute(m==1?0:1);break;}
   case "toggle:game":{var s=SettingRead("game-mode");try{CSharpSetItemValue("game-mode",s[1]=="1"?"0":"1");}catch{}break;}
   case "cycle:sleep":{var s=SettingRead("sleeptimer");int n;if(int.TryParse(s[1],out n))try{CSharpSetItemValue("sleeptimer",((n+1)%5).ToString());}catch{}break;}
   case "open:picture":ClosePanel();LaunchHome("show:picture");return;
   case "open:ambient":ClosePanel();LaunchHome("show:ambient");return;
   case "open:config":ClosePanel();LaunchHome("show:config");return;
   case "open:settings":ClosePanel();LaunchHome("show:2");return;
   case "open:system":ClosePanel();LaunchHome("show:6");return;
   case "open:tvsettings":ClosePanel();LaunchApp("org.tizen.menu");return;
   case "open:home":ClosePanel();LaunchApp("com.samsung.tv.bixby-promotion");return;
  }
  RefreshSettingsTab();
 }
 static int LaunchHome(string page){
  IntPtr c;int r=app_control_create(out c);if(r!=0)return r;
  try{r=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");if(r==0)r=app_control_add_extra_data(c,"quiet_page",page);if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);return r;}
  finally{app_control_destroy(c);}
 }
 // ---- remote shortcuts: a key is grabbed by name through the Wayland key router while a rule uses it ----
 // Rules come from Home ("key=action" lines) and are kept here, so they come back when the helper starts at boot.
 [DllImport("libecore_wl2.so.1")] [return:MarshalAs(UnmanagedType.U1)] static extern bool ecore_wl2_window_keygrab_set(IntPtr win,string key,int mod,int notMod,int priority,int mode);
 [DllImport("libecore_wl2.so.1")] [return:MarshalAs(UnmanagedType.U1)] static extern bool ecore_wl2_window_keygrab_unset(IntPtr win,string key,int mod,int anyMod);
 [DllImport("libsource-api.so")] static extern int connect_source(int sourceType);
 [DllImport("libvconf.so.0")] static extern int vconf_get_int(string key,out int value);
 [DllImport("libvconf.so.0")] static extern int vconf_set_int(string key,int value);
 [DllImport("libdali2-csharp-binder.so",EntryPoint="CSharp_Dali_GetNativeWindowHandler")] static extern IntPtr DaliNativeWindow(IntPtr window);
 const int grabShared=1,grabTopmost=2,grabExclusive=3,grabOverride=4; // Ecore_Wl2_Window_Keygrab_Mode
 // The Ecore_Wl2 window behind a NUI window: NUI keeps the accessor internal, so it is reached by reflection.
 static IntPtr NativeWindow(Window w){
  const System.Reflection.BindingFlags any=System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
  try{var m=typeof(Window).GetMethod("GetNativeWindowHandler",any,null,Type.EmptyTypes,null);if(m!=null)return (IntPtr)m.Invoke(w,null);}catch(Exception x){Tlog("remap handler "+x.GetType().Name);}
  try{var p=typeof(BaseHandle).GetProperty("SwigCPtr",any);if(p!=null)return DaliNativeWindow(((HandleRef)p.GetValue(w)).Handle);}catch(Exception x){Tlog("remap swig "+x.GetType().Name);}
  return IntPtr.Zero;
 }
 Window keyWin;readonly Dictionary<string,string> remap=new Dictionary<string,string>();readonly HashSet<string> grabbed=new HashSet<string>();bool remapHeld;
 static string RemapFile(){return System.IO.Path.Combine(SharedDir("config"),"remap.txt");}
 static Dictionary<string,string> ParseRemap(string text){
  var d=new Dictionary<string,string>();
  foreach(var line in (text??"").Split('\n')){int i=line.IndexOf('=');if(i<=0)continue;string k=line.Substring(0,i).Trim(),v=line.Substring(i+1).Trim();
   if(Regex.IsMatch(k,@"^XF86[A-Za-z0-9]+$")&&Regex.IsMatch(v,@"^(none|home|panel|backlight|assist|src:\d{1,3}|app:[A-Za-z0-9._-]+|atv:[^=;\n]{1,60})$"))d[k]=v;}
  return d;
 }
 void LoadRemap(){try{string f=RemapFile();if(File.Exists(f)){remap.Clear();foreach(var kv in ParseRemap(File.ReadAllText(f)))remap[kv.Key]=kv.Value;}}catch(Exception x){Tlog("remap load "+x.GetType().Name);}}
 void SetRemap(string text){
  var d=ParseRemap(text);remap.Clear();foreach(var kv in d)remap[kv.Key]=kv.Value;
  try{File.WriteAllText(RemapFile(),string.Join("\n",remap.Select(kv=>kv.Key+"="+kv.Value)));}catch(Exception x){Tlog("remap save "+x.GetType().Name);}
  ApplyRemap();
 }
 void ApplyRemap(){
  try{
   if(keyWin==null){
    keyWin=new Window("BelAirKeys",new Rectangle(0,0,1,1),true);keyWin.BackgroundColor=new Color(0,0,0,0);keyWin.SetAcceptFocus(false);
    keyWin.KeyEvent+=OnRemapKey;
    keyWin.Show();
   }
   if(keyWin!=null){
    IntPtr h=NativeWindow(keyWin);if(h==IntPtr.Zero){Tlog("remap no native window");return;}
    if(!grabbed.Contains("XF86Home")){bool hk=ecore_wl2_window_keygrab_set(h,"XF86Home",0,0,0,grabOverride)||ecore_wl2_window_keygrab_set(h,"XF86Home",0,0,0,grabExclusive);if(hk)grabbed.Add("XF86Home");Tlog("home key grab "+(hk?"ok":"refused"));}
    foreach(var k in grabbed.ToList())if(k!="XF86Home"&&!remap.ContainsKey(k)){ecore_wl2_window_keygrab_unset(h,k,0,0);grabbed.Remove(k);Tlog("remap release "+k);}
    foreach(var k in remap.Keys)if(!grabbed.Contains(k)){
     bool ok=ecore_wl2_window_keygrab_set(h,k,0,0,0,grabOverride)||ecore_wl2_window_keygrab_set(h,k,0,0,0,grabExclusive);
     if(ok)grabbed.Add(k);Tlog("remap grab "+k+" "+(ok?"ok":"refused"));}
   }
   bool want=true; // the Home key is always held for BelAir OS
   if(want&&!remapHeld){remapHeld=true;System.Threading.Interlocked.Increment(ref haBusy);KeepWarm();}
   else if(!want&&remapHeld){remapHeld=false;haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}
   try{File.WriteAllText("/tmp/belair-remap.txt",DateTime.Now.ToString("o")+"\nrules="+remap.Count+"\ngrabbed="+string.Join(",",grabbed)+"\n");}catch{}
  }catch(Exception x){Tlog("remap fail "+x.GetType().Name+" "+x.Message);}
 }
 // The assistant's key works both ways: held, it listens until released (like a walkie-talkie);
 // tapped, it listens until a pause in speech. Repeats sent while it is held are ignored.
 static readonly Stopwatch lastAssistPress=new Stopwatch();static long lastAssistHeld;static bool assistKeyHeld;static long assistKeyLast;static readonly Stopwatch assistKeyClock=new Stopwatch();
 void OnRemapKey(object o,Window.KeyEventArgs e){
  if(e.Key==null)return;
  if(e.Key.State==Key.StateType.Up){
   if(assistKeyHeld&&remap.TryGetValue(e.Key.KeyPressedName,out var ua)&&ua=="assist"){
    assistKeyHeld=false;long held=assistKeyClock.ElapsedMilliseconds;lastAssistHeld=held;Tlog("assist key up "+held+"ms");
    if(held>450&&assistStage==1){assistStop=true;Tlog("assist released after "+held+"ms");}
   }
   return;
  }
  if(e.Key.State!=Key.StateType.Down)return;
  string k=e.Key.KeyPressedName,act;
  if(remap.TryGetValue(k,out var da)&&da=="assist"){
   long since=assistKeyHeld?assistKeyClock.ElapsedMilliseconds-assistKeyLast:long.MaxValue;
   if(since<300){assistKeyLast=assistKeyClock.ElapsedMilliseconds;return;} // auto-repeat while held
   // Bluetooth delivers the two taps of a double press up to ~1.2 s apart; a press right after a hold is not one.
   long gap=lastAssistPress.IsRunning?lastAssistPress.ElapsedMilliseconds:long.MaxValue;
   bool twice=gap<1400&&lastAssistHeld<=450;lastAssistPress.Restart();lastAssistHeld=0;
   Tlog("assist key down gap="+(gap==long.MaxValue?-1:gap)+"ms"+(twice?" double":""));
   if(twice){CancelAssist();assistKeyHeld=false;return;}
   assistKeyHeld=true;assistKeyClock.Restart();assistKeyLast=0;}
  if(k=="XF86Home"){Tlog("home key -> BelAir OS");if(panelWin!=null)ClosePanel();LaunchApp("com.samsung.tv.bixby-promotion");return;}
  if(!remap.TryGetValue(k,out act))return;
  Tlog("remap "+k+" -> "+act);RunRemap(act);
 }
 static void RunRemap(string act){
  try{
   if(act=="none")return;
   if(act=="panel"){if(miniMod!=null&&self!=null&&self.assistWin==null&&self.panelWin==null){self.ReopenScreen();return;}self?.TogglePanel(0);return;}
   if(act=="home"){LaunchApp("com.samsung.tv.bixby-promotion");return;}
   if(act=="backlight"){ToggleBacklight();return;}
   if(act=="assist"){self?.Assist();return;}
   if(act.StartsWith("vol:")){int v=int.Parse(act.Substring(4));int rc=sound_manager_set_master_volume(v);Tlog("assist volume "+v+" rc="+rc);return;}
   if(act.StartsWith("atvurl:")){
    string url=act.Substring(7);int r0=connect_source(13);if(r0>=0)LaunchApp("org.tizen.tv-viewer");
    Task.Run(()=>{HaPost("/api/services/media_player/turn_on","{\"entity_id\":\""+atvEntity+"\"}");
     bool ok=HaPost("/api/services/media_player/play_media","{\"entity_id\":\""+atvEntity+"\",\"media_content_type\":\"url\",\"media_content_id\":"+JsonSerializer.Serialize(url)+"}");Tlog("assist open url "+ok);});
    return;}
   if(act.StartsWith("atvopen:")){
    // the title's page link first (it opens the app on it); if the Apple TV refuses the link, the app alone
    string rest=act.Substring(8);int bar=rest.IndexOf('|');if(bar<0)return;string name=rest.Substring(0,bar),url=rest.Substring(bar+1);
    int r1=connect_source(13);if(r1>=0)LaunchApp("org.tizen.tv-viewer");
    Task.Run(()=>{try{string ent="{\"entity_id\":\""+atvEntity+"\"}";HaPost("/api/services/media_player/turn_on",ent);
     bool page=HaPost("/api/services/media_player/play_media","{\"entity_id\":\""+atvEntity+"\",\"media_content_type\":\"url\",\"media_content_id\":"+JsonSerializer.Serialize(url)+"}");
     if(page)System.Threading.Thread.Sleep(1200);
     bool app=HaPost("/api/services/media_player/select_source","{\"entity_id\":\""+atvEntity+"\",\"source\":"+JsonSerializer.Serialize(name)+"}");
     Tlog("screen deep "+name+" page="+page+" app="+app+" "+url);}catch(Exception x){Tlog("screen deep "+x.GetType().Name);}});
    return;}
   if(act.StartsWith("app:")){LaunchApp(act.Substring(4));return;}
   if(act.StartsWith("src:")){int r=connect_source(int.Parse(act.Substring(4)));Tlog("remap source rc="+r);if(r>=0)LaunchApp("org.tizen.tv-viewer");return;}
   if(act.StartsWith("atv:")){
    // An app on the Apple TV: HDMI 1 in front, then Home Assistant asks the Apple TV to open it.
    int r=connect_source(13);if(r>=0)LaunchApp("org.tizen.tv-viewer");string name=act.Substring(4);
    Task.Run(()=>{try{string ent="{\"entity_id\":\""+atvEntity+"\"}";HaPost("/api/services/media_player/turn_on",ent);
     bool ok=HaPost("/api/services/media_player/select_source","{\"entity_id\":\""+atvEntity+"\",\"source\":"+JsonSerializer.Serialize(name)+"}");Tlog("remap atv "+name+" "+ok);}catch(Exception x){Tlog("remap atv "+x.GetType().Name);}});
   }
  }catch(Exception x){Tlog("remap run "+x.GetType().Name);}
 }
 // The TV's light strip: the LAN light switches at once; turning it on also puts its screen sync (DreamView) back.
 static DateTime lastBacklight;
 static void ToggleBacklight(){
  if((DateTime.UtcNow-lastBacklight).TotalSeconds<1.5)return;
  lastBacklight=DateTime.UtcNow;
  Task.Run(()=>{try{
   string json=HaGet("/api/states/light.h6099"),state="";
   if(json!=null)using(var doc=JsonDocument.Parse(json))state=Str(doc.RootElement,"state");
   bool on=state!="on";
   bool ok=HaPost("/api/services/light/"+(on?"turn_on":"turn_off"),"{\"entity_id\":\"light.h6099\"}");
   if(on){System.Threading.Thread.Sleep(3000);HaPost("/api/services/switch/turn_on","{\"entity_id\":\"switch.tv_backlight_3_lite_dreamview\"}");}
   Tlog("backlight "+(on?"on":"off")+" "+ok);
  }catch(Exception x){Tlog("backlight "+x.GetType().Name);}});
 }
 static int LaunchApp(string id){
  IntPtr c;int r=app_control_create(out c);if(r!=0)return r;
  try{r=app_control_set_app_id(c,id);if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);return r;}
  finally{app_control_destroy(c);}
 }

 // ---- privacy switches: Samsung's own stop files. A unit that names one in ConditionPathExists=! does not start
 // while the file exists, so the choice outlives a restart. Removing the file lets the service start again. ----
 const string atvEntity="media_player.appletv_appletv";
 // The Apple TV lists its apps only while it is awake: the last list seen is kept for when it sleeps.
 static string AtvApps(){
  string cache=System.IO.Path.Combine(SharedDir("config"),"atv-apps.txt"),found="",state="?";
  try{string json=HaGet("/api/states/"+atvEntity);
   if(json!=null)using(var doc=JsonDocument.Parse(json)){JsonElement attr,list;state=Str(doc.RootElement,"state");
    if(doc.RootElement.TryGetProperty("attributes",out attr)&&attr.TryGetProperty("source_list",out list)&&list.ValueKind==JsonValueKind.Array)
     found=string.Join("\n",list.EnumerateArray().Where(x=>x.ValueKind==JsonValueKind.String).Select(x=>x.GetString()).Where(x=>x!=""&&x.Length<=60&&x.IndexOfAny(new[]{'\n','=',';'})<0).Take(80));}
  }catch(Exception x){Tlog("atv apps "+x.GetType().Name);}
  try{if(found!="")File.WriteAllText(cache,found);else if(File.Exists(cache))found=File.ReadAllText(cache);}catch{}
  Tlog("atv apps state="+state+" n="+(found==""?0:found.Split('\n').Length)+" json="+(state!="?"));
  return found;
 }
 const string stopDir="/opt/usr/share/systemd/system",adIdKey="db/setting/ad_id_opt_out";
 static readonly Dictionary<string,string[]> privacyGroups=new Dictionary<string,string[]>{
  {"ads",new[]{"pisa-service"}},
  {"analysis",new[]{"canalysis-daemon"}},
  {"voice",new[]{"com.samsung.tv.bixby-prov","com.samsung.tv.context-aware-agent","com.samsung.tv.context-aware-service","com.samsung.tv.farfieldvoice","com.samsung.tv.ondevice-voice","com.samsung.tv.voiceid-service","com.samsung.tv.wakeupless","org.tizen.voice-app","org.tizen.voice-client","com.samsung.tv.AICompanionAgent","com.samsung.tv.ai-interpreter-service"}},
 };
 // Samsung collection services without a stop file come back after a full reboot. systemd's D-Bus API lets an
 // app read their state and, when systemd accepts the caller, stop and runtime-mask them again.
 static readonly string[] collectUnits={"org.tizen.tv.sp-kpi.service","issue_report_agent.service","adagent-service.service","pisa-service.service","contents-ui-detector-service.service","contents-recognition-service.service","screen-analysis-service-manager.service","com.samsung.tv.context-aware-service.service","slive-provider-daemon.service","bms.service","com.samsung.tv.ai-interpreter-service.service","org.tizen.voice-app.service"};
 [DllImport("libgio-2.0.so.0")] static extern IntPtr g_bus_get_sync(int busType,IntPtr cancellable,out IntPtr error);
 [DllImport("libgio-2.0.so.0")] static extern IntPtr g_dbus_connection_call_sync(IntPtr conn,string name,string path,string iface,string method,IntPtr parameters,IntPtr replyType,int flags,int timeout,IntPtr cancellable,out IntPtr error);
 [DllImport("libglib-2.0.so.0")] static extern IntPtr g_variant_new_string(string s);
 [DllImport("libglib-2.0.so.0")] static extern IntPtr g_variant_new_boolean(int b);
 [DllImport("libglib-2.0.so.0")] static extern IntPtr g_variant_new_strv(string[] strv,IntPtr length);
 [DllImport("libglib-2.0.so.0")] static extern IntPtr g_variant_new_tuple(IntPtr[] children,UIntPtr n);
 [DllImport("libglib-2.0.so.0")] static extern IntPtr g_variant_get_child_value(IntPtr v,UIntPtr i);
 [DllImport("libglib-2.0.so.0")] static extern IntPtr g_variant_get_variant(IntPtr v);
 [DllImport("libglib-2.0.so.0")] static extern IntPtr g_variant_get_string(IntPtr v,IntPtr length);
 [DllImport("libglib-2.0.so.0")] static extern void g_variant_unref(IntPtr v);
 [DllImport("libglib-2.0.so.0")] static extern void g_error_free(IntPtr e);
 static IntPtr systemBus;static string busError="";
 static IntPtr SystemdCall(string path,string iface,string method,IntPtr args){
  IntPtr err;
  if(systemBus==IntPtr.Zero){systemBus=g_bus_get_sync(1,IntPtr.Zero,out err);if(err!=IntPtr.Zero){busError=ErrText(err);return IntPtr.Zero;}}
  var r=g_dbus_connection_call_sync(systemBus,"org.freedesktop.systemd1",path,iface,method,args,IntPtr.Zero,0,5000,IntPtr.Zero,out err);
  if(err!=IntPtr.Zero){busError=ErrText(err);return IntPtr.Zero;}
  return r;
 }
 static string ErrText(IntPtr err){string m=Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(err,8))??"?";g_error_free(err);return m;}
 static IntPtr VTuple(params IntPtr[] items){return g_variant_new_tuple(items,(UIntPtr)items.Length);}
 static string FirstString(IntPtr reply,bool boxed){
  if(reply==IntPtr.Zero)return null;
  var c=g_variant_get_child_value(reply,UIntPtr.Zero);var v=boxed?g_variant_get_variant(c):c;
  string s=Marshal.PtrToStringAnsi(g_variant_get_string(v,IntPtr.Zero));
  if(boxed)g_variant_unref(v);g_variant_unref(c);g_variant_unref(reply);return s;
 }
 static string UnitState(string unit){
  string path=FirstString(SystemdCall("/org/freedesktop/systemd1","org.freedesktop.systemd1.Manager","LoadUnit",VTuple(g_variant_new_string(unit))),false);
  if(path==null)return "?";
  string active=FirstString(SystemdCall(path,"org.freedesktop.DBus.Properties","Get",VTuple(g_variant_new_string("org.freedesktop.systemd1.Unit"),g_variant_new_string("ActiveState"))),true);
  if(active==null)return "?";
  string sub=FirstString(SystemdCall(path,"org.freedesktop.DBus.Properties","Get",VTuple(g_variant_new_string("org.freedesktop.systemd1.Unit"),g_variant_new_string("SubState"))),true)??"";
  return active+"/"+sub;
 }
 // A oneshot unit that already ran stays "active/exited" with no process left: not running.
 static bool UnitRunning(string st){var a=st.Split('/')[0];return (a=="active"||a=="activating"||a=="reloading")&&!st.EndsWith("/exited");}
 // collect=1 when nothing runs, 2 when some came back, 0 when all run; collectup = how many are running.
 static string CollectState(){
  int up=0,known=0;foreach(var u in collectUnits){var st=UnitState(u);if(st=="?")continue;known++;if(UnitRunning(st))up++;}
  if(known==0){Tlog("collect state unknown: "+busError);return "collect=-1";}
  return "collect="+(up==0?1:up==known?0:2)+";collectup="+up;
 }
 static string CutCollect(bool cut){
  string[] units=collectUnits;
  IntPtr r;
  if(cut)r=SystemdCall("/org/freedesktop/systemd1","org.freedesktop.systemd1.Manager","MaskUnitFiles",VTuple(g_variant_new_strv(units,(IntPtr)units.Length),g_variant_new_boolean(1),g_variant_new_boolean(1)));
  else r=SystemdCall("/org/freedesktop/systemd1","org.freedesktop.systemd1.Manager","UnmaskUnitFiles",VTuple(g_variant_new_strv(units,(IntPtr)units.Length),g_variant_new_boolean(1)));
  bool denied=r==IntPtr.Zero&&busError.Contains("ccess");if(r!=IntPtr.Zero)g_variant_unref(r);else Tlog("collect mask: "+busError);
  int fails=0;
  foreach(var u in units){
   if(cut&&!UnitRunning(UnitState(u)))continue;
   var j=SystemdCall("/org/freedesktop/systemd1","org.freedesktop.systemd1.Manager",cut?"StopUnit":"StartUnit",VTuple(g_variant_new_string(u),g_variant_new_string("replace")));
   if(j!=IntPtr.Zero)g_variant_unref(j);else{fails++;if(busError.Contains("ccess"))denied=true;Tlog("collect "+(cut?"stop ":"start ")+u+": "+busError);}
  }
  Tlog("collect "+(cut?"cut":"restore")+" fails="+fails+" denied="+denied);
  return denied?"denied":fails==0?"ok":"fail";
 }
 // ---- TV health in Home Assistant, and the collection cut kept after a reboot ----
 // Every 5 minutes: free memory, swap, whether BelAir OS runs and whether Samsung collection services came back,
 // posted as sensor.belair_tv* and binary_sensor.belair_tv_collecte. Unless the owner switched the collection back on
 // (collect-allowed file), services that came back (full reboot, respawn) are cut again through Home Assistant, at
 // most once an hour.
 [DllImport("libcapi-appfw-app-manager.so.0")] static extern int app_manager_is_running(string appId,out byte running);
 static System.Threading.Timer healthTimer;static DateTime lastAutoCut=DateTime.MinValue;static string lastAutoResult="",collectAllowFile="";
 static void StartHealth(string dataDir){
  collectAllowFile=System.IO.Path.Combine(dataDir,"collect-allowed");
  healthTimer=new System.Threading.Timer(_=>HealthTick(),null,90000,300000);
 }
 static int Field(string state,string key){foreach(var kv in state.Split(';')){var p=kv.Split('=');int v;if(p.Length==2&&p[0]==key&&int.TryParse(p[1],out v))return v;}return -1;}
 static void HealthTick(){
  try{
   long avail=-1,swapTotal=0,swapFree=0;
   foreach(var l in File.ReadLines("/proc/meminfo")){var p=l.Split(new[]{' ',':'},StringSplitOptions.RemoveEmptyEntries);long v;if(p.Length<2||!long.TryParse(p[1],out v))continue;
    if(p[0]=="MemAvailable")avail=v/1024;else if(p[0]=="SwapTotal")swapTotal=v/1024;else if(p[0]=="SwapFree")swapFree=v/1024;}
   byte run;bool home=app_manager_is_running("com.samsung.tv.bixby-promotion",out run)==0&&run!=0;
   string cs=CollectState();int up=Field(cs,"collectup");bool allowed=collectAllowFile!=""&&File.Exists(collectAllowFile);
   if(up>0&&!allowed&&DateTime.UtcNow-lastAutoCut>TimeSpan.FromHours(1)){
    lastAutoCut=DateTime.UtcNow;var r=CutCollect(true);
    if(r=="denied"){HaPost("/api/services/shell_command/tv_cut_collect","{}");System.Threading.Thread.Sleep(5000);cs=CollectState();up=Field(cs,"collectup");r=up==0?"ok":"fail";}
    lastAutoResult=DateTime.Now.ToString("dd/MM HH:mm")+" "+r;Tlog("auto cut "+r+" "+cs);
   }
   string status=up>0&&!allowed?"Collecte revenue":avail>=0&&avail<150?"Mémoire basse":!home?"BelAir OS arrêté":"OK";
   var attrs=new Dictionary<string,object>{{"friendly_name","TV · BelAir OS"},{"icon","mdi:television"},{"belair_os",home},{"memoire_libre_mo",avail},
    {"swap_utilise_mo",swapTotal-swapFree},{"collecte_services_actifs",up},{"collecte_autorisee",allowed},{"derniere_recoupe",lastAutoResult},
    {"assistant_depuis",procStart.ToString("dd/MM HH:mm")},{"assistant_memoire_mo",OwnRssMb()}};
   // every 5 min, nothing of ours on screen: hand the garbage of the last fetches back to the system
   if(!bannerVisible&&!panelShown)TrimMemory();
   PostState("sensor.belair_tv",status,attrs);
   PostState("sensor.belair_tv_memoire_libre",avail.ToString(),new Dictionary<string,object>{{"friendly_name","TV · mémoire libre"},{"unit_of_measurement","MB"},{"state_class","measurement"},{"icon","mdi:memory"}});
   PostState("sensor.belair_tv_swap",(swapTotal-swapFree).ToString(),new Dictionary<string,object>{{"friendly_name","TV · swap utilisé"},{"unit_of_measurement","MB"},{"state_class","measurement"},{"icon","mdi:swap-horizontal"}});
   PostState("binary_sensor.belair_tv_collecte",up>0?"on":"off",new Dictionary<string,object>{{"friendly_name","TV · collecte Samsung revenue"},{"device_class","problem"},{"services",up}});
  }catch(Exception x){Tlog("health "+x.GetType().Name+" "+x.Message);}
 }
 static long OwnRssMb(){try{foreach(var l in File.ReadLines("/proc/self/status"))if(l.StartsWith("VmRSS:"))return long.Parse(l.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries)[1])/1024;}catch{}return -1;}
 static void PostState(string entity,string state,Dictionary<string,object> attrs){
  HaPostJson("/api/states/"+entity,JsonSerializer.Serialize(new Dictionary<string,object>{{"state",state},{"attributes",attrs}}));
 }
 static string PrivacyState(){
  var parts=new List<string>();
  try{parts.Add(CollectState());}catch(Exception x){Tlog("collect "+x.GetType().Name+" "+x.Message);}
  foreach(var g in privacyGroups){int n=g.Value.Count(f=>File.Exists(System.IO.Path.Combine(stopDir,f)));parts.Add(g.Key+"="+(n==0?0:n==g.Value.Length?1:2));}
  int ad;parts.Add("adid="+(vconf_get_int(adIdKey,out ad)==0?(ad!=0?1:0):-1));
  bool writable=false;string probe=System.IO.Path.Combine(stopDir,".belair-probe");
  try{File.WriteAllText(probe,"");File.Delete(probe);writable=true;}catch(Exception x){Tlog("privacy probe "+x.GetType().Name+" "+x.Message);}
  parts.Add("writable="+(writable?1:0));
  return string.Join(";",parts);
 }
 static string SetPrivacy(string group,bool on){
  try{
   if(group=="adid")return vconf_set_int(adIdKey,on?1:0)==0?"ok":"fail";
   if(group=="collect"){
    try{if(collectAllowFile!=""){if(on)File.Delete(collectAllowFile);else File.WriteAllText(collectAllowFile,"");}}catch{}
    if(!on){var back=CutCollect(false);return back=="denied"?"reboot":back;}
    foreach(var g in privacyGroups.Keys.ToList())SetPrivacy(g,true);vconf_set_int(adIdKey,1);
    var r=CutCollect(true);if(r!="denied")return r;
    // systemd only obeys root: Home Assistant holds the TV's debug link and runs the cut as root.
    // Home Assistant answers only once the cut is over, after the HTTP timeout: watch the services instead.
    var sw=Stopwatch.StartNew();var post=Task.Run(()=>HaPost("/api/services/shell_command/tv_cut_collect","{}"));
    for(int i=0;i<14;i++){
     System.Threading.Thread.Sleep(5000);
     if(CollectState().StartsWith("collect=1"))return "ok";
     if(post.IsCompleted&&!post.Result&&sw.ElapsedMilliseconds<14000)return "noha";
    }
    return "fail";
   }
   string[] files;if(!privacyGroups.TryGetValue(group,out files))return "fail";
   foreach(var f in files){string p=System.IO.Path.Combine(stopDir,f);if(on){if(!File.Exists(p))File.WriteAllText(p,"");}else if(File.Exists(p))File.Delete(p);}
   Tlog("privacy "+group+"="+(on?1:0));return "ok";
  }catch(Exception x){Tlog("privacy "+group+" "+x.GetType().Name);return "denied";}
 }
 static int ReplyConfig(string state,string result,string apps=null){
  IntPtr c;int r=app_control_create(out c);if(r!=0)return r;
  try{
   r=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");
   if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_page","config");
   if(r==0)r=app_control_add_extra_data(c,"quiet_privacy_state",state);
   if(r==0&&result!=null)r=app_control_add_extra_data(c,"quiet_config_result",result);
   if(r==0&&!string.IsNullOrEmpty(apps))r=app_control_add_extra_data(c,"quiet_atv_apps",apps);
   if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
   return r;
  }finally{app_control_destroy(c);}
 }
 protected override void OnCreate(){base.OnCreate();self=this;Window.Default.Hide();try{sharedRoot=DirectoryInfo.SharedTrusted;}catch{}LoadRemap();ApplyRemap();
  Task.Run(()=>{try{if(File.Exists("/tmp/belair-collect-cut")){File.Delete("/tmp/belair-collect-cut");Tlog("collect file cut "+SetPrivacy("collect",true));}Tlog("collect "+CollectState());}catch(Exception x){Tlog("collect "+x.GetType().Name+" "+x.Message);}});
  try{StartHealth(DirectoryInfo.Data);}catch(Exception x){Tlog("health start "+x.Message);}
  // Open the Home Assistant connection now: the first TLS handshake and JIT otherwise land on the first button press.
  Task.Run(()=>{try{var sw=Stopwatch.StartNew();HaStatesJson("");Tlog("warmup "+sw.ElapsedMilliseconds+"ms");}catch{}});}
 static readonly DateTime procStart=Process.GetCurrentProcess().StartTime;
 static void Tlog(string m){try{var f="/tmp/quiet-ha-timing.txt";if(File.Exists(f)&&new FileInfo(f).Length>40000)File.Delete(f);File.AppendAllText(f,DateTime.Now.ToString("HH:mm:ss.fff")+" "+m+"\n");}catch{}}
 protected override void OnAppControlReceived(AppControlReceivedEventArgs e){
  base.OnAppControlReceived(e);Tlog("recv up="+(int)(DateTime.Now-procStart).TotalMilliseconds+"ms");
  // Commands that act on the home (Home Assistant services, Apple TV, Plex, banners) are accepted from BelAir's Home only.
  string caller="";try{caller=e.ReceivedAppControl.CallerApplicationId??"";}catch{}
  string shotDone;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_shot_done",out shotDone)){if(caller=="com.samsung.tv.bixby-promotion")HomeShotDone(shotDone??"");return;}
  if(caller!="com.samsung.tv.bixby-promotion"){
   foreach(var key in new[]{"quiet_ha_calls","quiet_ha_calls_silent","quiet_ha_domain","quiet_ha_batch","quiet_channel","quiet_plex_play","quiet_govee_scene","quiet_toast","quiet_remap","quiet_privacy","quiet_privacy_request"}){
    string v;if(e.ReceivedAppControl.ExtraData.TryGet(key,out v)){Tlog("refused "+key+" from "+(caller==""?"?":caller));if(idleTimer==null&&!watchHeld)Exit();return;}
   }
  }string kind;bool preload=e.ReceivedAppControl.ExtraData.TryGet("launch_type",out kind)&&kind=="preload";
  string toast;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_toast",out toast)&&!string.IsNullOrEmpty(toast)){string mode;if(!e.ReceivedAppControl.ExtraData.TryGet("quiet_toast_mode",out mode))mode="active";if(mode=="window"){string tt;if(!e.ReceivedAppControl.ExtraData.TryGet("quiet_toast_title",out tt))tt="BelAir OS";ShowBanner(tt,toast);return;}ToastProbe(toast,mode);if(idleTimer==null)Exit();return;}
  string panelText;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_panel",out panelText))SavePanel(panelText);
  string panelTheme,panelWall;bool gotTheme=e.ReceivedAppControl.ExtraData.TryGet("quiet_panel_theme",out panelTheme);e.ReceivedAppControl.ExtraData.TryGet("quiet_panel_wall",out panelWall);
  if(gotTheme){SaveTheme(panelTheme,panelWall);string other;if(!e.ReceivedAppControl.ExtraData.TryGet("quiet_watch",out other)&&!e.ReceivedAppControl.ExtraData.TryGet("quiet_panel_toggle",out other)){if(idleTimer==null&&!watchHeld&&panelWin==null)Exit();return;}}
  string panelRecipe;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_panel_recipe",out panelRecipe)){ShowPanelRecipe(panelRecipe??"");KeepWarm();return;}
  string panelToggle;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_panel_toggle",out panelToggle)){int ptab=0;string pt;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_panel_tab",out pt))int.TryParse(pt,out ptab);TogglePanel(ptab);if(panelWin!=null)KeepWarm();else if(idleTimer==null)Exit();return;}
  string remapText;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_remap",out remapText)){SetRemap(remapText);string w0;if(!e.ReceivedAppControl.ExtraData.TryGet("quiet_watch",out w0)){if(idleTimer==null)Exit();return;}}
  string privacy,privacyReq;bool wantPrivacy=e.ReceivedAppControl.ExtraData.TryGet("quiet_privacy",out privacy)&&!string.IsNullOrEmpty(privacy);
  if(wantPrivacy||e.ReceivedAppControl.ExtraData.TryGet("quiet_privacy_request",out privacyReq)){
   if(wantPrivacy&&privacy.StartsWith("collect=")){
    bool cutOn=privacy=="collect=1";ReplyConfig(PrivacyState(),cutOn?"working":null);
    haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);KeepWarm();
    Task.Run(()=>{try{var res=SetPrivacy("collect",cutOn);ReplyConfig(PrivacyState(),res);}catch(Exception x){Tlog("collect "+x.Message);}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
    return;
   }
   string outcome=null;if(wantPrivacy){var pv=privacy.Split('=');outcome=pv.Length==2?SetPrivacy(pv[0],pv[1]=="1"):"fail";}
   if(wantPrivacy){ReplyConfig(PrivacyState(),outcome);if(idleTimer==null)Exit();return;}
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);
   Task.Run(()=>{try{ReplyConfig(PrivacyState(),null,AtvApps());}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string watch;if(e.ReceivedAppControl.ExtraData.TryGet("quiet_watch",out watch)){if(watch=="1")StartWatch();else StopWatch();if(idleTimer==null&&!watchHeld)Exit();return;}
  string articleUrl;
  if(e.ReceivedAppControl.ExtraData.TryGet("quiet_article_request",out articleUrl)&&!string.IsNullOrEmpty(articleUrl)){
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);string au=articleUrl;
   Task.Run(()=>{try{ReplyArticle(FetchArticleJson(au));}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string plexPlay;
  if(e.ReceivedAppControl.ExtraData.TryGet("quiet_plex_play",out plexPlay)&&!string.IsNullOrEmpty(plexPlay)){
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);string pp=plexPlay;
   Task.Run(()=>{try{PlayOnPlex(pp);}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string mediaRequest,felixRequest,seriesRequest;
  bool wantSeries=e.ReceivedAppControl.ExtraData.TryGet("quiet_series_request",out seriesRequest)&&!string.IsNullOrEmpty(seriesRequest);
  string factsRequest;bool wantFacts=e.ReceivedAppControl.ExtraData.TryGet("quiet_facts_request",out factsRequest)&&factsRequest=="1";
  bool wantMedia=e.ReceivedAppControl.ExtraData.TryGet("quiet_media_request",out mediaRequest)&&!string.IsNullOrEmpty(mediaRequest);
  bool wantFelix=e.ReceivedAppControl.ExtraData.TryGet("quiet_felix_request",out felixRequest)&&(felixRequest=="1"||felixRequest=="2");
  string mobRequest;bool wantMob=e.ReceivedAppControl.ExtraData.TryGet("quiet_mobility_request",out mobRequest)&&mobRequest=="1";
  string findRequest;bool wantFind=e.ReceivedAppControl.ExtraData.TryGet("quiet_find_request",out findRequest)&&findRequest=="1";
  string mapRequest;bool wantMap=e.ReceivedAppControl.ExtraData.TryGet("quiet_basemap_request",out mapRequest)&&!string.IsNullOrEmpty(mapRequest);
  string recRequest;
  if(e.ReceivedAppControl.ExtraData.TryGet("quiet_recipes_request",out recRequest)&&!string.IsNullOrEmpty(recRequest)){
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);string rr=recRequest;
   Task.Run(()=>{try{if(rr.StartsWith("id:"))ReplyRecipes("quiet_recipe",FetchRecipeJson(rr.Substring(3)));else ReplyRecipes("quiet_recipes",FetchRecipesJson(rr=="fresh"));}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  if(wantMedia||wantFelix||wantSeries||wantFacts||wantMob||wantMap||wantFind){
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);bool hubs=mediaRequest=="all",wm=wantMedia,wf=wantFelix,live=felixRequest=="2";string sr=wantSeries?seriesRequest:null;bool wfa=wantFacts,wmo=wantMob,wfi=wantFind;string mq=wantMap?mapRequest:null;
   Task.Run(()=>{try{
    var mobTask=wmo?Task.Run(FetchMobilityJson):Task.FromResult<string>(null);
    var rainTask=wmo?Task.Run(FetchRainJson):Task.FromResult<string>(null);
    var findTask=wfi?Task.Run(FetchFindJson):Task.FromResult<string>(null);
    var mapTask=mq!=null?Task.Run(()=>FetchBasemapJson(mq)):Task.FromResult<string>(null);
    var mediaTask=wm?Task.Run(()=>FetchMediaJson(hubs)):Task.FromResult<string>(null);
    var felixTask=wf?Task.Run(()=>FetchFelixJson(live)):Task.FromResult<string>(null);
    var seriesTask=sr!=null?Task.Run(()=>FetchSeriesJson(sr)):Task.FromResult<string>(null);
    var factsTask=wfa?Task.Run(FetchFactsJson):Task.FromResult<string>(null);
    Task.WaitAll(mediaTask,felixTask,seriesTask,factsTask,mobTask,rainTask,mapTask,findTask);
    ReplyExtra(mediaTask.Result,felixTask.Result,seriesTask.Result,factsTask.Result,mobTask.Result,rainTask.Result,mapTask.Result,findTask.Result);
   }catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string goveeScene;
  if(e.ReceivedAppControl.ExtraData.TryGet("quiet_govee_scene",out goveeScene)&&!string.IsNullOrEmpty(goveeScene)){
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);string gs=goveeScene;
   Task.Run(()=>{try{SendGoveeScene(gs);}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string channel;
  if(e.ReceivedAppControl.ExtraData.TryGet("quiet_channel",out channel)&&channel=="france-2"){
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);string ch=channel;
   Task.Run(()=>{try{StartChannel(ch);}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string haCalls;bool silentCalls=false;
  if(!e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_calls",out haCalls)||string.IsNullOrEmpty(haCalls))silentCalls=e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_calls_silent",out haCalls)&&!string.IsNullOrEmpty(haCalls);
  if(!string.IsNullOrEmpty(haCalls)){
   // Silent calls (Apple TV channel start) never reply: a reply would pull Home back over the HDMI input.
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);string hc=haCalls;bool quiet=silentCalls;
   Task.Run(()=>{try{bool ok=HaCalls(hc);if(!quiet)ReplyHa(null,ok?"ok":"fail");}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string haStates,haDomain,haService,haEntity;
  bool wantStates=e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_states_request",out haStates)&&haStates=="1";
  bool wantAction=e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_domain",out haDomain)&e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_service",out haService)&e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_entity",out haEntity);
  string haPos; bool hasPos=e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_position",out haPos)&&haPos!=null&&haPos.Length>0;
  string haBatch; bool wantBatch=e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_batch",out haBatch)&&haBatch!=null&&haBatch.Length>0;
  string haSens;e.ReceivedAppControl.ExtraData.TryGet("quiet_ha_sensors",out haSens);
  if(wantStates||wantAction||wantBatch){
   // Stay warm between Home Assistant requests: a cold .NET start per command froze the UI for seconds
   // and two back-to-back launches could lose a command while the first instance was exiting.
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);
   string d=haDomain,sv=haService,en=haEntity,ps=hasPos?haPos:null,bt=wantBatch?haBatch:null,sn=haSens;bool ws=wantStates,wa=wantAction;
   // No app_launcher here: from the app sandbox it only timed out (focus=-1, up to 3 s); the reply app-control resumes Home.
   // Commands keep their own queue (in order) so they never wait behind a state read.
   Task.Run(()=>{try{
    bool ok=true;
    if(wa||bt!=null)lock(actLock){
     if(wa&&!HaActionAllowed(d,sv,en)){ok=false;Tlog("refused "+d+"."+sv);}
     else if(wa){
      string body=ps!=null?("{\"entity_id\":\""+en+"\",\"position\":"+ps+"}"):("{\"entity_id\":\""+en+"\"}");
      ok=HaPost("/api/services/"+d+"/"+sv,LocalLight(d+"/"+sv,body));
     }
     if(bt!=null)ok=HaBatch(bt)&&ok;
    }
    string data=null;var sw=Stopwatch.StartNew();
    if(ws)lock(haLock)data=HaStatesJson(sn);
    if(ws)Tlog("states "+sw.ElapsedMilliseconds+"ms bytes="+(data==null?0:data.Length));
    ReplyHa(data,(wa||bt!=null)?(ok?"ok":"fail"):null);
   }catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  string weatherRequest,metroRequest,trafficRequest,newsRequest;
  bool fetchWeather=e.ReceivedAppControl.ExtraData.TryGet("quiet_weather_request",out weatherRequest)&&weatherRequest=="1";
  bool fetchMetro=e.ReceivedAppControl.ExtraData.TryGet("quiet_metro_request",out metroRequest)&&metroRequest=="1";
  bool fetchTraffic=e.ReceivedAppControl.ExtraData.TryGet("quiet_traffic_request",out trafficRequest)&&trafficRequest=="1";
  bool fetchNews=e.ReceivedAppControl.ExtraData.TryGet("quiet_news_request",out newsRequest)&&newsRequest=="1";
  string linesRequest;bool fetchLines=e.ReceivedAppControl.ExtraData.TryGet("quiet_lines_request",out linesRequest)&&linesRequest=="1";
  string marketsRequest;bool fetchMarkets=e.ReceivedAppControl.ExtraData.TryGet("quiet_markets_request",out marketsRequest)&&marketsRequest=="1";
  string energyRequest;bool fetchEnergy=e.ReceivedAppControl.ExtraData.TryGet("quiet_energy_request",out energyRequest)&&energyRequest=="1";
  string photosRequest;
  if(e.ReceivedAppControl.ExtraData.TryGet("quiet_photos_request",out photosRequest)&&photosRequest=="1"){
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);
   Task.Run(()=>{try{FetchPhotos();}catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   if(!(fetchWeather||fetchMetro||fetchTraffic||fetchNews||fetchLines||fetchMarkets||fetchEnergy)){KeepWarm();return;}
  }
  if(fetchWeather||fetchMetro||fetchTraffic||fetchNews||fetchLines||fetchMarkets||fetchEnergy){
   // Same warm, off-main-thread path as Home Assistant: one request never blocks or kills another.
   haLast=DateTime.UtcNow;System.Threading.Interlocked.Increment(ref haBusy);
   bool fw=fetchWeather,fm=fetchMetro,ft=fetchTraffic,fn=fetchNews,fl=fetchLines,fk=fetchMarkets,fe=fetchEnergy;
   Task.Run(()=>{try{
    var weatherTask=fw?Task.Run(FetchWeather):Task.FromResult<WeatherSummary>(null);
    var metroTask=fm?Task.Run(FetchMetro):Task.FromResult<MetroSummary>(null);
    var alertsTask=(ft||fl)?Task.Run(FetchAlertsJson):Task.FromResult<string>(null); // traffic and line status share one download
    var newsTask=fn?Task.Run(FetchNews):Task.FromResult<NewsSummary>(null);
    var marketsTask=fk?Task.Run(FetchMarkets):Task.FromResult<List<MarketQuote>>(null);
    var energyTask=fe?Task.Run(FetchEnergyJson):Task.FromResult<string>(null);
    Task.WaitAll(weatherTask,metroTask,alertsTask,newsTask,marketsTask,energyTask);
    var traffic=ft?ParseTraffic(alertsTask.Result):null;
    int response=LaunchHome(weatherTask.Result,metroTask.Result,traffic,newsTask.Result,fl?ParseLines(alertsTask.Result):null,marketsTask.Result!=null&&marketsTask.Result.Count>0?JsonSerializer.Serialize(marketsTask.Result,new JsonSerializerOptions{IncludeFields=true}):null,energyTask.Result);
    try{File.WriteAllText("/tmp/quiet-home-bridge.txt",DateTime.UtcNow.ToString("o")+"\nweather_requested="+fw+"\nmetro_requested="+fm+"\ntraffic_requested="+ft+"\nnews_requested="+fn+"\ntraffic_alert="+(traffic!=null&&traffic.HasAlert)+"\nresult="+response+"\n");}catch{}
   }catch{}finally{haLast=DateTime.UtcNow;System.Threading.Interlocked.Decrement(ref haBusy);}});
   KeepWarm();return;
  }
  int result=0;
  if(!preload){IntPtr c;result=app_control_create(out c);if(result==0){try{
   result=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");
   if(result==0)result=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(result==0)result=app_control_add_extra_data(c,"quiet_page","settings");
   if(result==0)result=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
  }finally{app_control_destroy(c);}}}
  try{File.WriteAllText("/tmp/quiet-home-bridge.txt",DateTime.UtcNow.ToString("o")+"\npreload="+preload+"\nresult="+result+"\n");}catch{}
  if(idleTimer==null)Exit(); // when warm, the idle timer ends the process once in-flight work is done
 }
 void KeepWarm(){if(idleTimer!=null)return;idleTimer=new Tizen.NUI.Timer(15000);idleTimer.Tick+=(o,a)=>{if(haBusy==0&&(DateTime.UtcNow-haLast).TotalSeconds>=600){Exit();return false;}return true;};idleTimer.Start();}
 static string[] haUrls; static string haToken;
 static readonly object haLock=new object(),actLock=new object(),clientLock=new object(); static DateTime haLast=DateTime.UtcNow; static int haBusy; static HttpClient haClient; Tizen.NUI.Timer idleTimer;
 static void LoadHaConfig(){
  if(haUrls!=null)return;
  try{using(var doc=JsonDocument.Parse(File.ReadAllText("/opt/usr/apps/com.samsung.tv.quicklaunch/res/ha-config.json"))){
   var r=doc.RootElement;var list=new List<string>();
   if(r.TryGetProperty("base_url",out var b))list.Add(b.GetString().TrimEnd('/'));
   if(r.TryGetProperty("base_url_fallback",out var f))list.Add(f.GetString().TrimEnd('/'));
   haUrls=list.ToArray();haToken=r.GetProperty("token").GetString();
  }}catch{haUrls=new string[0];haToken="";}
 }
 // The agents may need longer than any other request (a model re-reading the whole home after a change): 50 s.
 static HttpClient haClientLong;
 static HttpClient HaClientLong(){
  lock(clientLock){
   if(haClientLong!=null)return haClientLong;
   var h=new HttpClientHandler();
   h.ServerCertificateCustomValidationCallback=(m,c,ch,er)=>er==System.Net.Security.SslPolicyErrors.None||m.RequestUri!=null&&IsPrivateHost(m.RequestUri.Host);
   var cl=new HttpClient(h){Timeout=TimeSpan.FromSeconds(50)};
   cl.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",haToken);
   haClientLong=cl;return cl;
  }
 }
 static HttpClient HaClient(){
  lock(clientLock){
  if(haClient!=null)return haClient;
  var h=new HttpClientHandler();
  // Only the local HA (private address, self-signed certificate) may skip validation; the remote URL must present a valid certificate.
  h.ServerCertificateCustomValidationCallback=(m,c,ch,er)=>er==System.Net.Security.SslPolicyErrors.None||m.RequestUri!=null&&IsPrivateHost(m.RequestUri.Host);
  var cl=new HttpClient(h);cl.Timeout=TimeSpan.FromSeconds(15);
  cl.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",haToken);
  haClient=cl;return cl;
  }
 }
 static string HaGet(string path){
  LoadHaConfig();
  foreach(var b in haUrls){try{using(var resp=HaClient().GetAsync(b+path).GetAwaiter().GetResult()){if(resp.IsSuccessStatusCode)return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();}}catch{}}
  return null;
 }
 // Every entity at once (≈860, ≈400 KB): parsed straight from the UTF-8 bytes, without a 2× larger string copy.
 static JsonDocument HaAllStates(){var bytes=HaGetBytes("/api/states");return bytes==null?null:JsonDocument.Parse(bytes);}
 // Govee lights exist twice in Home Assistant: the cloud entity (scenes, but 4–7 s per command)
 // and the LAN entity (~20 ms). Power, brightness and colours use the LAN one; only scenes go to the cloud.
 static readonly Dictionary<string,string> lanLight=new Dictionary<string,string>{{"light.salon_neon_rope_light","light.salon_neon"},{"light.bureau_lantern_floor_lamp","light.h1630_2"},{"light.uplighter_floor_lamp","light.h60b0"},{"light.tv_backlight_3_lite","light.h6099"}};
 static string LocalLight(string path,string body){
  if(!path.StartsWith("light/")||body.Contains("\"effect\""))return body;
  foreach(var kv in lanLight)body=body.Replace("\""+kv.Key+"\"","\""+kv.Value+"\"");
  return body;
 }
 static bool HaPost(string path,string body){
  LoadHaConfig();
  foreach(var b in haUrls){var sw=Stopwatch.StartNew();try{{var cl=HaClient();var ct=new StringContent(body,System.Text.Encoding.UTF8,"application/json");var resp=cl.PostAsync(b+path,ct).GetAwaiter().GetResult();Tlog("post "+path+" "+(int)resp.StatusCode+" "+sw.ElapsedMilliseconds+"ms");if(resp.IsSuccessStatusCode)return true;}}catch(Exception x){Tlog("post "+path+" fail "+sw.ElapsedMilliseconds+"ms "+x.GetType().Name);if(x is TaskCanceledException)return false;}}
  return false;
 }
 static string HaPostJson(string path,string body){
  LoadHaConfig();
  foreach(var b in haUrls){try{var ct=new StringContent(body,System.Text.Encoding.UTF8,"application/json");using(var resp=HaClient().PostAsync(b+path,ct).GetAwaiter().GetResult()){if(resp.IsSuccessStatusCode)return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();}}catch{}}
  return null;
 }
 // Service calls with data, in order, each after an optional wait "w" in ms: [{"p":"select/select_option","b":{...},"w":0},...].
 // Limited to the robot's services and to opening a link / pressing keys on the Apple TV.
 static bool HaCallAllowed(string path,JsonElement body){
  // entity_id may be a list (a scene or music mode sent to every bulb of a group): every entity must be allowed
  if(body.TryGetProperty("entity_id",out var eids)&&eids.ValueKind==JsonValueKind.Array){if(eids.GetArrayLength()==0||eids.GetArrayLength()>12)return false;foreach(var x in eids.EnumerateArray()){if(x.ValueKind!=JsonValueKind.String||!HaEntityAllowed(path,x.GetString()??""))return false;}return true;}
  return HaEntityAllowed(path,Str(body,"entity_id"));
 }
 static readonly Regex musicSelect=new Regex(@"^select\.[a-z0-9_]+_(music_mode|snapshot)(_\d+)?$"),govSwitch=new Regex(@"^switch\.[a-z0-9_]+_(music_mode|dreamview|bottom_light|side_light|ripple_light)(_\d+)?$");
 static bool HaEntityAllowed(string path,string entity){
  if(path=="select/select_option")return entity=="select.felix_mode_de_nettoyage"||musicSelect.IsMatch(entity);
  if(path=="switch/turn_on"||path=="switch/turn_off")return govSwitch.IsMatch(entity);
  if(path.StartsWith("vacuum/"))return entity=="vacuum.felix";
  if(path=="media_player/select_source"&&entity=="media_player.salon_tv_2")return true;
  if(path=="media_player/play_media"||path=="media_player/turn_on"||path=="media_player/select_source"||path=="media_player/media_play")return entity=="media_player.appletv_appletv";
  if(path=="remote/send_command")return entity=="remote.appletv_appletv";
  if(path=="light/turn_on"||path=="light/turn_off")return entity.StartsWith("light.");
  if(path=="button/press")return entity.StartsWith("button.")&&entity.EndsWith("_play_sound");
  return false;
 }
 // Raw Govee frames are limited to the known ones: the TV backlight's camera video mode (part of the screen, Cinéma),
 // read back from the light itself after setting it in the Govee app.
 static readonly HashSet<string> goveeFrames=new HashSet<string>{"33 05 00 00 08 22 00 02 32"};
 static readonly Dictionary<string,string> goveeDeviceIds=new Dictionary<string,string>();
 static string GoveeDeviceId(string entity){
  lock(goveeDeviceIds){if(goveeDeviceIds.TryGetValue(entity,out var d))return d;}
  string r=HaPostJson("/api/template","{\"template\":\"{{ device_id('"+entity+"') }}\"}");string id=(r??"").Trim();
  if(!Regex.IsMatch(id,"^[0-9a-f]{32}$"))return null;
  lock(goveeDeviceIds)goveeDeviceIds[entity]=id;return id;
 }
 static bool HaCalls(string json){
  bool all=true;
  try{using(var doc=JsonDocument.Parse(json)){int n=0;foreach(var call in doc.RootElement.EnumerateArray()){
   string path=Str(call,"p");var body=call.GetProperty("b");
   if(path=="govee/send_raw_ptreal"){
    string ent=Str(body,"entity_id"),frame=Str(body,"frame");
    if(!Regex.IsMatch(ent,"^light\\.[a-z0-9_]+$")||!goveeFrames.Contains(frame)){all=false;continue;}
    string dev=GoveeDeviceId(ent);if(dev==null){all=false;continue;}
    int pw=call.TryGetProperty("w",out var pwv)&&pwv.ValueKind==JsonValueKind.Number?pwv.GetInt32():0;if(pw>0)System.Threading.Thread.Sleep(Math.Min(pw,15000));n++;
    lock(actLock){if(!HaPost("/api/services/govee/send_raw_ptreal","{\"device_id\":\""+dev+"\",\"frame\":\""+frame+"\"}"))all=false;}
    continue;
   }
   if(!HaCallAllowed(path,body)){all=false;continue;}
   int wait=call.TryGetProperty("w",out var w)&&w.ValueKind==JsonValueKind.Number?w.GetInt32():(n>0?1500:0);n++;
   if(wait>0)System.Threading.Thread.Sleep(Math.Min(wait,15000));
   // Lights go straight out (local ones answer in ~20 ms; a cloud scene can take 7 s and must not hold up the rest).
   bool ok;string raw=LocalLight(path,body.GetRawText());
   if(path.StartsWith("light/"))ok=HaPost("/api/services/"+path,raw);else lock(actLock)ok=HaPost("/api/services/"+path,raw);
   if(!ok)all=false;
  }}}catch{all=false;}
  return all;
 }
 // Live channel on the Apple TV: leave any player, open the CANAL+ channel page, then Down and OK on its live entry.
 // With CANAL+ already open the page is ready in under 2 s; otherwise the app has to start first. No reply (it would pull Home over HDMI).
 static void StartChannel(string slug){
  const string atv="media_player.appletv_appletv",rmt="remote.appletv_appletv";
  string state="",app="";
  try{string json=HaGet("/api/states/"+atv);if(json!=null)using(var doc=JsonDocument.Parse(json)){state=Str(doc.RootElement,"state");app=Str(doc.RootElement.GetProperty("attributes"),"app_name");}}catch{}
  bool asleep=state==""||state=="off"||state=="standby"||state=="unavailable";bool warm=!asleep&&app=="CANAL+";
  Action<string> key=k=>HaPost("/api/services/remote/send_command","{\"entity_id\":\""+rmt+"\",\"command\":\""+k+"\"}");
  if(asleep){HaPost("/api/services/media_player/turn_on","{\"entity_id\":\""+atv+"\"}");System.Threading.Thread.Sleep(1500);}
  key("menu");System.Threading.Thread.Sleep(500);
  HaPost("/api/services/media_player/play_media","{\"entity_id\":\""+atv+"\",\"media_content_type\":\"url\",\"media_content_id\":\"https://www.canalplus.com/chaines/"+slug+"/\"}");
  System.Threading.Thread.Sleep(warm?2200:6500);
  key("down");System.Threading.Thread.Sleep(500);key("select");
  try{File.WriteAllText("/tmp/quiet-channel.txt",DateTime.Now.ToString("HH:mm:ss")+" "+slug+" warm="+warm+" from="+state+"/"+app+"\n");}catch{}
 }
 // ---- Govee scenes over the local network: the light's BLE "scene" packet 33 05 04 [code] wrapped in a LAN ptReal command (UDP 4003) ----
 static readonly HashSet<string> goveeSkus=new HashSet<string>{"H61D3","H1630"};
 static readonly Dictionary<string,string> goveeIp=new Dictionary<string,string>();static DateTime goveeScanAt=DateTime.MinValue;
 // Govee's own LAN discovery (multicast "scan", answers on UDP 4002) keeps the address right if the router hands out a new one.
 static void GoveeScan(){
  goveeScanAt=DateTime.UtcNow;
  try{using(var rx=new System.Net.Sockets.UdpClient()){
   rx.Client.SetSocketOption(System.Net.Sockets.SocketOptionLevel.Socket,System.Net.Sockets.SocketOptionName.ReuseAddress,true);
   rx.Client.Bind(new IPEndPoint(IPAddress.Any,4002));rx.Client.ReceiveTimeout=600;
   using(var tx=new System.Net.Sockets.UdpClient()){var m=System.Text.Encoding.UTF8.GetBytes("{\"msg\":{\"cmd\":\"scan\",\"data\":{\"account_topic\":\"reserve\"}}}");tx.Send(m,m.Length,new IPEndPoint(IPAddress.Parse("239.255.255.250"),4001));}
   var end=DateTime.UtcNow.AddSeconds(2);
   while(DateTime.UtcNow<end){try{var from=new IPEndPoint(IPAddress.Any,0);var d=rx.Receive(ref from);using(var doc=JsonDocument.Parse(d)){var data=doc.RootElement.GetProperty("msg").GetProperty("data");string sku=Str(data,"sku"),ip=Str(data,"ip");if(goveeSkus.Contains(sku)&&ip!="")goveeIp[sku]=ip;}}catch{}}
  }}catch{}
 }
 static void SendGoveeScene(string request){
  var p=request.Split('|');int code;if(p.Length<3||!goveeSkus.Contains(p[0])||!int.TryParse(p[2],out code)||code<=0||code>65535)return;
  byte[] param=new byte[0];if(p.Length>3&&p[3]!="")try{param=Convert.FromBase64String(p[3]);}catch{return;}
  if(param.Length>4000)return;
  if(!goveeIp.ContainsKey(p[0])&&(DateTime.UtcNow-goveeScanAt).TotalMinutes>=5)GoveeScan();
  string ip=goveeIp.TryGetValue(p[0],out var found)?found:p[1];IPAddress addr;if(!IPAddress.TryParse(ip,out addr))return;
  Func<byte[],string> packet=head=>{var b=new byte[20];Array.Copy(head,b,head.Length);byte x=0;for(int i=0;i<19;i++)x^=b[i];b[19]=x;return Convert.ToBase64String(b);};
  var frames=new List<string>{packet(new byte[]{0x33,0x01,0x01})};
  // Animation data first, as govee-local-api / govee2mqtt do: header a3 00 01 <count> 02, then 19-byte frames a3 <index>, the last indexed ff.
  if(param.Length>0){
   var stream=new List<byte>{0xA3,0x00,0x01,0x00,0x02};int count=0,lastIndex=1;
   foreach(var b in param){if(stream.Count%19==0){count++;stream.Add(0xA3);lastIndex=stream.Count;stream.Add((byte)count);}stream.Add(b);}
   stream[lastIndex]=0xFF;stream[3]=(byte)(count+1);
   for(int o=0;o<stream.Count;o+=19)frames.Add(packet(stream.GetRange(o,Math.Min(19,stream.Count-o)).ToArray()));
  }
  frames.Add(packet(new byte[]{0x33,0x05,0x04,(byte)(code&0xFF),(byte)((code>>8)&0xFF)}));
  var msg=System.Text.Encoding.UTF8.GetBytes("{\"msg\":{\"cmd\":\"ptReal\",\"data\":{\"command\":[\""+string.Join("\",\"",frames)+"\"]}}}");
  // The neon's Wi-Fi drops packets: send three times over about a second (a repeated scene just restarts it).
  using(var u=new System.Net.Sockets.UdpClient()){foreach(int wait in new[]{0,400,600}){System.Threading.Thread.Sleep(wait);u.Send(msg,msg.Length,new IPEndPoint(addr,4003));}}
  try{File.WriteAllText("/tmp/quiet-govee.txt",DateTime.Now.ToString("HH:mm:ss")+" "+p[0]+" "+ip+" "+code+" frames="+frames.Count+(goveeIp.ContainsKey(p[0])?" (scan)":" (fallback)")+"\n");}catch{}
 }
 // Services the Home screen uses; anything else is refused even from Home.
 static bool HaActionAllowed(string domain,string service,string entity){
  if(string.IsNullOrEmpty(entity)||!entity.StartsWith(domain+"."))return false;
  switch(domain){
   case "light":case "switch":return service=="turn_on"||service=="turn_off"||service=="toggle";
   case "cover":return service=="set_cover_position"||service=="open_cover"||service=="close_cover"||service=="stop_cover";
   case "scene":return service=="turn_on";
   case "vacuum":return service=="start"||service=="pause"||service=="return_to_base"||service=="stop"||service=="locate";
   case "automation":return service=="turn_on"||service=="turn_off";
   case "button":return service=="press";
   default:return false;
  }
 }
 static bool HaBatch(string json){
  bool all=true;
  try{using(var doc=JsonDocument.Parse(json)){foreach(var a in doc.RootElement.EnumerateArray()){
   string d=a.GetProperty("d").GetString(),s=a.GetProperty("s").GetString(),ent=a.GetProperty("e").GetString();
   if(d==null||s==null||ent==null)continue;
   if(!ent.Split(',').All(x=>HaActionAllowed(d,s,x))){all=false;continue;}
   string eid;
   if(ent.IndexOf(',')>=0){var parts=ent.Split(',');eid="[";for(int i=0;i<parts.Length;i++)eid+=(i>0?",":"")+"\""+parts[i]+"\"";eid+="]";}
   else eid="\""+ent+"\"";
   if(!HaPost("/api/services/"+d+"/"+s,"{\"entity_id\":"+eid+"}"))all=false;
  }}}catch{all=false;}
  return all;
 }
 static bool SensorWanted(string id,string[] patterns){
  foreach(var p in patterns){int star=p.IndexOf('*');
   if(star<0){if(id==p)return true;}
   else if(id.Length>=p.Length-1&&id.StartsWith(p.Substring(0,star))&&id.EndsWith(p.Substring(star+1)))return true;}
  return false;
 }
 static string HaStatesJson(string sensors){
  var all=HaAllStates();if(all==null)return null;
  var patterns=string.IsNullOrEmpty(sensors)?new string[0]:sensors.Split(',');
  var ms=new MemoryStream();
  try{using(var w=new Utf8JsonWriter(ms)){w.WriteStartArray();using(var doc=all){
   var lan=new Dictionary<string,(string st,int bri)>();
   foreach(var s in doc.RootElement.EnumerateArray()){string lid=Str(s,"entity_id");if(!lanLight.ContainsValue(lid))continue;string lst=Str(s,"state");if(lst!="on"&&lst!="off")continue;
    int lb=-1;if(s.TryGetProperty("attributes",out var lat)&&lat.TryGetProperty("brightness",out var lbv)&&lbv.ValueKind==JsonValueKind.Number)lb=lbv.GetInt32();lan[lid]=(lst,lb);}
   foreach(var s in doc.RootElement.EnumerateArray()){
   string id=s.GetProperty("entity_id").GetString();if(id==null)continue;
   if(id.StartsWith("select.")&&(id.EndsWith("_music_mode")||id.EndsWith("_snapshot"))){w.WriteStartObject();w.WriteString("entity",id);w.WriteString("state",Str(s,"state"));w.WriteNumber("pos",-1);w.WriteStartArray("options");if(s.TryGetProperty("attributes",out var sa)&&sa.TryGetProperty("options",out var so)&&so.ValueKind==JsonValueKind.Array)foreach(var o in so.EnumerateArray())w.WriteStringValue(o.GetString()??"");w.WriteEndArray();w.WriteEndObject();continue;}
   if(!(id.StartsWith("cover.")||id.StartsWith("light.")||id.StartsWith("switch.")||SensorWanted(id,patterns)))continue;
   if(id.StartsWith("light.")&&id.Contains("_segment_"))continue;
   string state=s.TryGetProperty("state",out var st)?st.GetString():"";
   int pos=-1;
   if(id.StartsWith("cover.")&&s.TryGetProperty("attributes",out var at)&&at.TryGetProperty("current_position",out var cp)&&cp.ValueKind==JsonValueKind.Number)pos=cp.GetInt32();
   // Colour lights also report brightness, current scene and the scenes they offer (for the Govee-style panel).
   if(id.StartsWith("light.")&&s.TryGetProperty("attributes",out var la)&&la.TryGetProperty("supported_color_modes",out var cm)&&cm.ValueKind==JsonValueKind.Array&&cm.EnumerateArray().Any(m=>m.GetString()!="onoff"&&m.GetString()!="brightness")){
    int bri=la.TryGetProperty("brightness",out var b)&&b.ValueKind==JsonValueKind.Number?b.GetInt32():-1;
    if(lanLight.TryGetValue(id,out var lid2)&&lan.TryGetValue(lid2,out var lv)){state=lv.st;if(lv.bri>=0)bri=lv.bri;}
    var effects=la.TryGetProperty("effect_list",out var el)&&el.ValueKind==JsonValueKind.Array?el.EnumerateArray().Select(x=>x.GetString()??"").Where(x=>x!=""&&x!="none").ToArray():new string[0];
    w.WriteStartObject();w.WriteString("entity",id);w.WriteString("state",state);w.WriteNumber("pos",pos);w.WriteNumber("bri",bri);w.WriteString("effect",Str(la,"effect"));w.WriteString("rgb",RgbHex(la));
    w.WriteStartArray("effects");foreach(var x in effects)w.WriteStringValue(x);w.WriteEndArray();w.WriteBoolean("color",true);w.WriteEndObject();continue;
   }
   w.WriteStartObject();w.WriteString("entity",id);w.WriteString("state",state);w.WriteNumber("pos",pos);w.WriteEndObject();
  }}w.WriteEndArray();}}catch{return null;}
  return System.Text.Encoding.UTF8.GetString(ms.ToArray());
 }
 // current colour of a light as #RRGGBB (rgb_color, else derived from the colour temperature), "" when unknown
 static string RgbHex(JsonElement la)
 {
  try{
   if(la.TryGetProperty("rgb_color",out var rc)&&rc.ValueKind==JsonValueKind.Array&&rc.GetArrayLength()==3)
    return "#"+string.Concat(rc.EnumerateArray().Select(v=>Math.Max(0,Math.Min(255,(int)v.GetDouble())).ToString("X2")));
  }catch{}
  return "";
 }
 static int ReplyHa(string data,string result){
  IntPtr c;int r=app_control_create(out c);if(r!=0)return r;
  try{
   r=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");
   if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_page","ha");
   if(r==0&&data!=null)r=app_control_add_extra_data(c,"quiet_ha_data",data);
   if(r==0&&result!=null)r=app_control_add_extra_data(c,"quiet_ha_result",result);
   if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
   return r;
  }finally{app_control_destroy(c);}
 }
 static string FetchAlertsJson(){
  try{
   var handler=new HttpClientHandler{AutomaticDecompression=System.Net.DecompressionMethods.GZip|System.Net.DecompressionMethods.Deflate};
   using(var client=new HttpClient(handler)){
    client.Timeout=TimeSpan.FromSeconds(10);client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    return client.GetStringAsync("https://paris-mobilites.fr/api_map_alerts.php").GetAwaiter().GetResult();
   }
  }catch{return null;}
 }
 static string ParseLines(string json){
  if(json==null)return null;
  try{
   {
    var metros=new[]{"1","2","3","3bis","4","5","6","7","7bis","8","9","10","11","12","13","14"};
    var rers=new[]{"a","b","c","d","e"};
    var result=new List<object>();
    using(var doc=JsonDocument.Parse(json)){
     var alerts=doc.RootElement.GetProperty("alerts");
     foreach(var c in metros)result.Add(LineStat(alerts,"metro/"+c,"metro",c));
     foreach(var c in rers)result.Add(LineStat(alerts,"rer/"+c,"rer",c.ToUpperInvariant()));
    }
    return JsonSerializer.Serialize(result);
   }
  }catch{return null;}
 }
 static object LineStat(JsonElement alerts,string full,string kind,string label){
  int st=0;string hdr="",desc="";
  foreach(var a in alerts.EnumerateArray()){
   try{
    if(a.TryGetProperty("ended",out var e)&&e.ValueKind==JsonValueKind.True)continue;
    if(a.TryGetProperty("equipment",out var eq)&&eq.ValueKind==JsonValueKind.True)continue;
    if(!a.TryGetProperty("lines",out var ls)||ls.ValueKind!=JsonValueKind.Array)continue;
    bool match=false;foreach(var l in ls.EnumerateArray())if(l.ValueKind==JsonValueKind.String&&string.Equals(l.GetString(),full,StringComparison.OrdinalIgnoreCase)){match=true;break;}
    if(!match)continue;
    int sev=a.TryGetProperty("severity",out var sv)&&sv.ValueKind==JsonValueKind.Number?sv.GetInt32():3;
    int s=sev>=4?2:1;
    if(s>st||hdr==""){if(s>st)st=s;
     if(a.TryGetProperty("header",out var h2)&&h2.ValueKind==JsonValueKind.String)hdr=h2.GetString()??hdr;
     if(a.TryGetProperty("description",out var d2)&&d2.ValueKind==JsonValueKind.String)desc=d2.GetString()??desc;}
   }catch{}
  }
  return new{kind,label,status=st,header=hdr,desc=desc};
 }
 static WeatherSummary FetchWeather(){
  var w=FetchWeatherOpenMeteo();
  if(w!=null&&w.Days.Count>0)return w;
  var m=FetchWeatherMetNo();
  return m!=null&&m.Days.Count>0?m:w;
 }
 static bool RainFree(JsonElement current,JsonElement root){
  double now=current.TryGetProperty("precipitation",out var pn)?pn.GetDouble():0,soon=0;
  if(root.TryGetProperty("minutely_15",out var mq)&&mq.TryGetProperty("precipitation",out var mp))foreach(var v in mp.EnumerateArray())if(v.ValueKind==JsonValueKind.Number)soon+=v.GetDouble();
  return now<0.05&&soon<0.1;
 }
 static WeatherSummary FetchWeatherOpenMeteo(double lat=48.8566,double lon=2.3522,string tz="Europe/Paris"){
  var result=new WeatherSummary();
  string url="https://api.open-meteo.com/v1/forecast?latitude="+lat.ToString(CultureInfo.InvariantCulture)+"&longitude="+lon.ToString(CultureInfo.InvariantCulture)+"&current=temperature_2m,weather_code,precipitation,cloud_cover&minutely_15=precipitation&forecast_minutely_15=4&hourly=temperature_2m,apparent_temperature,precipitation_probability,wind_speed_10m,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone="+Uri.EscapeDataString(tz)+"&forecast_days=7";
  string json=null;
  for(int attempt=0;attempt<3&&string.IsNullOrEmpty(json);attempt++){
   if(attempt>0)System.Threading.Thread.Sleep(1200);
   try{using(var client=new HttpClient()){client.Timeout=TimeSpan.FromSeconds(6);json=client.GetStringAsync(url).GetAwaiter().GetResult();}}catch{json=null;}
  }
  if(string.IsNullOrEmpty(json))return null;
  try{
    using(var data=JsonDocument.Parse(json)){
     var root=data.RootElement;var current=root.GetProperty("current");var hourly=root.GetProperty("hourly");var daily=root.GetProperty("daily");
     double temperature=current.GetProperty("temperature_2m").GetDouble();result.Code=current.GetProperty("weather_code").GetInt32();
     // Open-Meteo's "current" code is the hour's forecast: rain or snow announced while nothing falls now nor in the next
     // hour reads wrong on the screen, so the sky's cover is shown instead.
     bool wet=result.Code>=51&&result.Code<=67||result.Code>=71&&result.Code<=77||result.Code>=80&&result.Code<=86;
     // Météo-France's nowcast, when there, says whether it rains right now.
     var mf=FetchRainMeteoFrance();double mfNow=-1;
     if(mf!=null){var cur=mf.Where(x=>x.Item1>=DateTime.Now.AddMinutes(-5)&&x.Item1<=DateTime.Now.AddMinutes(10)).ToList();mfNow=cur.Count>0?cur.Max(x=>x.Item2):mf[0].Item2;}
     if(wet&&mf!=null&&mfNow==0&&mf.All(x=>x.Item2==0)||wet&&mf==null&&RainFree(current,root)){int cover=current.TryGetProperty("cloud_cover",out var cc)?cc.GetInt32():100;result.Code=cover>=85?3:cover>=40?2:1;}
     else if(!wet&&mfNow>0)result.Code=mfNow>=2?65:mfNow>=1?63:61;
     DateTime localNow;if(!DateTime.TryParse(current.GetProperty("time").GetString(),CultureInfo.InvariantCulture,DateTimeStyles.None,out localNow))localNow=DateTime.Now;
     var hourTimes=hourly.GetProperty("time");var hourTemps=hourly.GetProperty("temperature_2m");var hourFeels=hourly.GetProperty("apparent_temperature");var hourRain=hourly.GetProperty("precipitation_probability");var hourWind=hourly.GetProperty("wind_speed_10m");var hourCodes=hourly.GetProperty("weather_code");
     string format="0";var culture=CultureInfo.InvariantCulture;
     for(int i=0;i<hourTimes.GetArrayLength();i++){
      DateTime time;if(!DateTime.TryParse(hourTimes[i].GetString(),CultureInfo.InvariantCulture,DateTimeStyles.None,out time)||time.AddHours(1)<=localNow)continue;
      result.Hours.Add(new WeatherHour{
       Time=time.ToString("HH:mm",CultureInfo.InvariantCulture),
       Day=time.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
       Temperature=R0(hourTemps[i].GetDouble()).ToString(format,culture)+"°",
       FeelsLike=R0(hourFeels[i].GetDouble()).ToString(format,culture)+"°",
       Precipitation=Math.Round(hourRain[i].GetDouble()).ToString(format,culture)+"%",
       Wind=Math.Round(hourWind[i].GetDouble()).ToString(format,culture),
       Code=hourCodes[i].GetInt32()
      });
     }
     var dates=daily.GetProperty("time");var codes=daily.GetProperty("weather_code");var highs=daily.GetProperty("temperature_2m_max");var lows=daily.GetProperty("temperature_2m_min");
     daily.TryGetProperty("precipitation_probability_max",out var rains);
     double high=highs[0].GetDouble();double low=lows[0].GetDouble();
     result.Temperature=R0(temperature).ToString(format,culture)+"°";
     result.Condition=WeatherDescription(result.Code);
     result.High=R0(high).ToString(format,culture)+"°";
     result.Low=R0(low).ToString(format,culture)+"°";
     for(int i=0;i<Math.Min(7,dates.GetArrayLength());i++){
      int code=codes[i].GetInt32();
      result.Days.Add(new WeatherDay{
       Date=dates[i].GetString()??"",Code=code,
       High=R0(highs[i].GetDouble()).ToString(format,culture)+"°",
       Low=R0(lows[i].GetDouble()).ToString(format,culture)+"°",
       Condition=WeatherDescription(code),
       Rain=rains.ValueKind==JsonValueKind.Array&&i<rains.GetArrayLength()&&rains[i].ValueKind==JsonValueKind.Number?Math.Round(rains[i].GetDouble()).ToString(format,culture)+"%":""
      });
     }
    }
  }catch{return null;}
  return result;
 }
 static WeatherSummary FetchWeatherMetNo(){
  const string url="https://api.met.no/weatherapi/locationforecast/2.0/complete?lat=48.86&lon=2.35";
  string json=null;
  for(int attempt=0;attempt<2&&string.IsNullOrEmpty(json);attempt++){
   if(attempt>0)System.Threading.Thread.Sleep(1000);
   try{using(var client=new HttpClient()){client.Timeout=TimeSpan.FromSeconds(7);client.DefaultRequestHeaders.Add("User-Agent","BelAirOS-TV/1.0");json=client.GetStringAsync(url).GetAwaiter().GetResult();}}catch{json=null;}
  }
  if(string.IsNullOrEmpty(json))return null;
  try{
   var result=new WeatherSummary();var culture=CultureInfo.InvariantCulture;string fmt="0";
   using(var data=JsonDocument.Parse(json)){
    var series=data.RootElement.GetProperty("properties").GetProperty("timeseries");if(series.GetArrayLength()==0)return null;
    DateTime localNow=DateTime.Now;
    var inst0=series[0].GetProperty("data").GetProperty("instant").GetProperty("details");
    result.Code=MetNoCode(MetNoSymbol(series[0]));result.Condition=WeatherDescription(result.Code);
    result.Temperature=R0(inst0.GetProperty("air_temperature").GetDouble()).ToString(fmt,culture)+"°";
    var dayMin=new Dictionary<string,double>();var dayMax=new Dictionary<string,double>();var dayCode=new Dictionary<string,int>();var dayOrder=new List<string>();
    for(int i=0;i<series.GetArrayLength();i++){
     var el=series[i];DateTime t;
     if(!DateTime.TryParse(el.GetProperty("time").GetString(),CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out t))continue;
     t=t.ToLocalTime();
     var det=el.GetProperty("data").GetProperty("instant").GetProperty("details");
     double temp=det.GetProperty("air_temperature").GetDouble();
     double wind=det.TryGetProperty("wind_speed",out var ws)?ws.GetDouble()*3.6:0;
     int code=MetNoCode(MetNoSymbol(el));
     if(t.AddHours(1)>localNow&&result.Hours.Count<96)result.Hours.Add(new WeatherHour{
      Time=t.ToString("HH:mm",CultureInfo.InvariantCulture),Day=t.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
      Temperature=R0(temp).ToString(fmt,culture)+"°",FeelsLike=R0(temp).ToString(fmt,culture)+"°",
      Precipitation=MetNoPrecipPct(MetNoPrecip(el)),Wind=Math.Round(wind).ToString(fmt,culture),Code=code});
     string day=t.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
     if(!dayMin.ContainsKey(day)){dayMin[day]=temp;dayMax[day]=temp;dayOrder.Add(day);}else{if(temp<dayMin[day])dayMin[day]=temp;if(temp>dayMax[day])dayMax[day]=temp;}
     if(t.Hour>=12&&t.Hour<=14||!dayCode.ContainsKey(day))dayCode[day]=code;
    }
    foreach(var day in dayOrder){if(result.Days.Count>=7)break;int code=dayCode.TryGetValue(day,out var cc)?cc:result.Code;
     result.Days.Add(new WeatherDay{Date=day,Code=code,High=R0(dayMax[day]).ToString(fmt,culture)+"°",Low=R0(dayMin[day]).ToString(fmt,culture)+"°",Condition=WeatherDescription(code)});}
    if(result.Days.Count>0){result.High=result.Days[0].High;result.Low=result.Days[0].Low;}
   }
   return result.Days.Count>0?result:null;
  }catch{return null;}
 }
 static string MetNoSymbol(JsonElement el){
  var data=el.GetProperty("data");
  foreach(var k in new[]{"next_1_hours","next_6_hours","next_12_hours"})
   if(data.TryGetProperty(k,out var nx)&&nx.TryGetProperty("summary",out var sm)&&sm.TryGetProperty("symbol_code",out var sc))return sc.GetString()??"";
  return "";
 }
 static double MetNoPrecip(JsonElement el){
  var data=el.GetProperty("data");
  foreach(var k in new[]{"next_1_hours","next_6_hours"})
   if(data.TryGetProperty(k,out var nx)&&nx.TryGetProperty("details",out var de)&&de.TryGetProperty("precipitation_amount",out var pa))return pa.GetDouble();
  return 0;
 }
 static string MetNoPrecipPct(double mm){int p=mm<=0?0:mm<0.2?20:mm<1?50:mm<3?75:90;return p.ToString(CultureInfo.InvariantCulture)+"%";}
 static int MetNoCode(string sym){
  if(string.IsNullOrEmpty(sym))return 3;
  int u=sym.IndexOf('_');string b=u>=0?sym.Substring(0,u):sym;
  switch(b){
   case "clearsky":return 0;case "fair":return 1;case "partlycloudy":return 2;case "cloudy":return 3;case "fog":return 45;
   case "lightrainshowers":case "rainshowers":case "heavyrainshowers":return 80;
   case "lightrain":case "drizzle":return 51;case "rain":return 63;case "heavyrain":return 65;
   case "lightsleet":case "sleet":case "heavysleet":case "lightsleetshowers":case "sleetshowers":case "heavysleetshowers":return 67;
   case "lightsnow":case "snow":case "heavysnow":case "lightsnowshowers":case "snowshowers":case "heavysnowshowers":return 73;
  }
  if(b.Contains("thunder"))return 95;if(b.Contains("snow"))return 73;if(b.Contains("sleet"))return 67;if(b.Contains("rain")||b.Contains("showers"))return 63;if(b.Contains("fog"))return 45;
  return 3;
 }
 static string WeatherDescription(int code){
  if(code==0)return "Ciel dégagé";
  if(code==1)return "Peu nuageux";
  if(code==2)return "Éclaircies";
  if(code==3)return "Couvert";
  if(code==45||code==48)return "Brouillard";
  if(code>=51&&code<=57)return "Bruine";
  if(code>=61&&code<=67)return "Pluie";
  if(code>=71&&code<=77)return "Neige";
  if(code>=80&&code<=82)return "Averses";
  if(code==85||code==86)return "Averses de neige";
  if(code>=95)return "Orage";
  return "Temps variable";
 }
 static MetroSummary FetchMetro(){
  var result=new MetroSummary();
  const string url="https://paris-mobilites.fr/api_map_next.php?slug=bel-air-paris";
  try{
   using(var client=new HttpClient()){
    client.Timeout=TimeSpan.FromSeconds(7);
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    string json=client.GetStringAsync(url).GetAwaiter().GetResult();
    using(var data=JsonDocument.Parse(json)){
     var root=data.RootElement;
     result.Available=root.TryGetProperty("available",out var available)&&available.GetBoolean();
     if(root.TryGetProperty("updated",out var updated))result.Updated=updated.GetString()??"";
     if(root.TryGetProperty("source",out var source))result.Source=source.GetString()??"";
     if(root.TryGetProperty("next",out var next)&&next.ValueKind==JsonValueKind.Array){
      foreach(var item in next.EnumerateArray()){
       if(!item.TryGetProperty("line",out var line)||line.GetString()!="6")continue;
       if(item.TryGetProperty("canceled",out var canceled)&&canceled.GetBoolean())continue;
       result.Next.Add(new MetroDeparture{
        Destination=item.TryGetProperty("destination",out var destination)?destination.GetString()??"":"",
        Time=item.TryGetProperty("time",out var time)?time.GetString()??"":"",
        Minutes=item.TryGetProperty("minutes",out var minutes)?Math.Max(0,minutes.GetInt32()):0,
        Realtime=item.TryGetProperty("realtime",out var realtime)&&realtime.GetBoolean(),
        AtStop=item.TryGetProperty("atStop",out var atStop)&&atStop.GetBoolean()
       });
       if(result.Next.Count>=16)break;
      }
     }
     result.Available=result.Available&&result.Next.Count>0;
    }
   }
  }catch{}
  return result;
 }
 static TrafficSummary ParseTraffic(string json){
  var result=new TrafficSummary();
  if(json==null)return result;
  try{
   {
    using(var data=JsonDocument.Parse(json)){
     var root=data.RootElement;
     result.Available=root.TryGetProperty("alerts",out var alerts)&&alerts.ValueKind==JsonValueKind.Array;
     if(root.TryGetProperty("updated",out var updated)&&updated.ValueKind==JsonValueKind.String)result.Updated=updated.GetString()??"";
     if(result.Available)foreach(var alert in alerts.EnumerateArray()){
      try{
       if(alert.TryGetProperty("ended",out var ended)&&ended.ValueKind==JsonValueKind.True)continue;
       if(alert.TryGetProperty("equipment",out var equipment)&&equipment.ValueKind==JsonValueKind.True)continue;
       var now=DateTimeOffset.Now;DateTimeOffset starts,ends;
       if(alert.TryGetProperty("start",out var start)&&start.ValueKind==JsonValueKind.String&&DateTimeOffset.TryParse(start.GetString(),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out starts)&&starts>now)continue;
       if(alert.TryGetProperty("end",out var end)&&end.ValueKind==JsonValueKind.String&&DateTimeOffset.TryParse(end.GetString(),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out ends)&&ends<now)continue;
       if(!alert.TryGetProperty("lines",out var lines)||lines.ValueKind!=JsonValueKind.Array)continue;
       bool lineSix=false;foreach(var line in lines.EnumerateArray())if(line.ValueKind==JsonValueKind.String&&string.Equals(line.GetString(),"metro/6",StringComparison.OrdinalIgnoreCase)){lineSix=true;break;}
       if(!lineSix)continue;
       result.HasAlert=true;
       if(alert.TryGetProperty("header",out var header)&&header.ValueKind==JsonValueKind.String)result.Header=header.GetString()??"Perturbation sur la ligne 6";
       if(alert.TryGetProperty("description",out var description)&&description.ValueKind==JsonValueKind.String)result.Description=description.GetString()??"";
       if(alert.TryGetProperty("effect",out var effect)&&effect.ValueKind==JsonValueKind.String)result.Effect=effect.GetString()??"Information trafic";
       break;
      }catch{continue;}
     }
    }
   }
  }catch{}
  return result;
 }
 static HttpClient WebClient(int seconds){
  var h=new HttpClientHandler{AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate};
  var c=new HttpClient(h){Timeout=TimeSpan.FromSeconds(seconds)};
  c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (SMART-TV; Linux; Tizen 9.0) AppleWebKit/537.36 (KHTML, like Gecko) Version/9.0 TV Safari/537.36");
  c.DefaultRequestHeaders.AcceptLanguage.ParseAdd("fr-FR,fr;q=0.9");
  return c;
 }
 // Free, complete articles with a photo on every item: franceinfo and France 3 (public broadcaster), 20 Minutes,
 // BFM Bourse and The Conversation (researchers' analyses). Sections with two sources are merged by date.
 static readonly string[] articleHosts={"franceinfo.fr","francetvinfo.fr","20minutes.fr","tradingsat.com","theconversation.com","magcentre.fr","gothamist.com","thecity.nyc","thecityreporter.nyc"};
 static bool ArticleHostAllowed(string url){Uri uri;return Uri.TryCreate(url,UriKind.Absolute,out uri)&&(uri.Scheme=="https"||uri.Scheme=="http")&&articleHosts.Any(h=>uri.Host==h||uri.Host.EndsWith("."+h));}
 static NewsSummary FetchNews(){
  var result=new NewsSummary{Updated=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)};
  try{
   using(var client=WebClient(9)){
    var tasks=new[]{
     FetchMerged(client,"Paris",new[]{"France 3 Paris","https://france3-regions.francetvinfo.fr/paris-ile-de-france/rss","20 Minutes","https://www.20minutes.fr/feeds/rss-paris.xml"}),
     // Orléans and around; anything about Chécy comes first
     FetchMerged(client,"Orléans",new[]{"France 3 Loiret","https://france3-regions.francetvinfo.fr/centre-val-de-loire/loiret/rss","Magcentre","https://www.magcentre.fr/feed/"},"chécy","checy"),
     FetchMerged(client,"New York",new[]{"Gothamist","https://gothamist.com/feed","The City","https://www.thecity.nyc/feed/"}),
     FetchMerged(client,"France",new[]{"franceinfo","https://www.francetvinfo.fr/france.rss","20 Minutes","https://www.20minutes.fr/feeds/rss-societe.xml"}),
     FetchMerged(client,"Monde",new[]{"franceinfo","https://www.francetvinfo.fr/monde.rss","20 Minutes","https://www.20minutes.fr/feeds/rss-monde.xml"}),
     FetchNewsSection(client,"Bourse","BFM Bourse","https://www.tradingsat.com/rssbourse.xml"),
     FetchNewsSection(client,"Analyses","The Conversation","https://theconversation.com/fr/articles.atom")
    };
    Task.WaitAll(tasks);
    result.Sections.AddRange(tasks.Select(task=>task.Result));
    // No photo in the feed: take the article page's own (og:image), only on the sites articles are read from.
    var bare=result.Sections.SelectMany(section=>section.Items).Where(item=>item.Image==""&&ArticleHostAllowed(item.Url)).Take(12).ToList();
    Task.WaitAll(bare.Select(item=>Task.Run(()=>{try{string page=client.GetStringAsync(item.Url).GetAwaiter().GetResult();string og=WebUtility.HtmlDecode(MetaContent(page,"og:image"));if(og.StartsWith("http"))item.Image=og;}catch{}})).ToArray());
    // Thumbnails go to shared/trusted: same-author apps (Quiet Home) may read it, and Home has no network access.
    var all=result.Sections.SelectMany(section=>section.Items).Where(item=>item.Image.StartsWith("http")).ToList();
    Task.WaitAll(all.Select(item=>Task.Run(()=>{item.Image=CacheImage(client,item.Image,"news");})).ToArray());
    PruneDir(SharedDir("news"),new HashSet<string>(result.Sections.SelectMany(section=>section.Items).Where(item=>item.Image!="").Select(item=>System.IO.Path.GetFileName(item.Image))),0);
   }
  }catch{}
  return result;
 }
 // Two feeds in one section: newest first, and each source keeps at least one of the five places.
 static async Task<NewsSection> FetchMerged(HttpClient client,string name,string[] pairs,params string[] boost){
  var parts=new List<Task<NewsSection>>();
  for(int i=0;i+1<pairs.Length;i+=2)parts.Add(FetchNewsSection(client,name,pairs[i],pairs[i+1],boost.Length>0?15:5));
  var done=await Task.WhenAll(parts);
  bool Boosted(NewsArticle a){string t=(a.Title+" "+a.Summary).ToLowerInvariant();return boost.Any(b=>t.Contains(b));}
  var all=done.SelectMany(p=>p.Items).OrderByDescending(a=>boost.Length>0&&Boosted(a)).ThenByDescending(a=>a.Sort).ToList();
  var pick=all.Take(5).ToList();
  foreach(var p in done){if(p.Items.Count>0&&!pick.Any(a=>a.Source==p.Items[0].Source)&&pick.Count>0){pick[pick.Count-1]=p.Items.OrderByDescending(a=>a.Sort).First();}}
  var section=new NewsSection{Name=name};section.Items.AddRange(pick.OrderByDescending(a=>boost.Length>0&&Boosted(a)).ThenByDescending(a=>a.Sort));return section;
 }
 static async Task<NewsSection> FetchNewsSection(HttpClient client,string name,string source,string url,int max=5){
  var section=new NewsSection{Name=name};
  try{
   using(var response=await client.GetAsync(url)){
    response.EnsureSuccessStatusCode();
    string xml=await response.Content.ReadAsStringAsync();
    var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null};
    using(var input=new StringReader(xml))
    using(var reader=XmlReader.Create(input,settings)){
     var document=XDocument.Load(reader);
     foreach(var node in document.Descendants().Where(element=>element.Name.LocalName=="item"||element.Name.LocalName=="entry")){
      string title=CleanNewsText(ChildValue(node,"title"));
      if(title=="")continue;
      string rawSummary=ChildValue(node,"description","summary","encoded","content");
      string summary=CleanNewsText(rawSummary);
      string link=ChildValue(node,"link");
      if(link==""){
       var linkNode=node.Elements().FirstOrDefault(element=>element.Name.LocalName=="link");
       if(linkNode!=null)link=(string)linkNode.Attribute("href")??"";
      }
      if(link.Contains("/replay-jt/")||link.Contains("/replay-magazine/"))continue; // TV replays: video only, no text
      string image="";
      foreach(var element in node.Elements()){
       string local=element.Name.LocalName,type=(string)element.Attribute("type")??"";
       if((local=="enclosure"||local=="content"||local=="thumbnail")&&element.Attribute("url")!=null&&(type==""||type.StartsWith("image"))){image=(string)element.Attribute("url");break;}
      }
      if(image=="")foreach(var element in node.Elements().Where(e=>e.Name.LocalName=="content"||e.Name.LocalName=="encoded"||e.Name.LocalName=="description"||e.Name.LocalName=="summary")){
       var im=Regex.Match(element.Value??"",@"<img[^>]+src=[""']?(https?://[^""'\s>]+)");if(im.Success){image=WebUtility.HtmlDecode(im.Groups[1].Value);break;}}
      string published=ChildValue(node,"pubDate","published","updated","date");
      DateTimeOffset parsed;
      long sort=0;
      if(DateTimeOffset.TryParse(published,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out parsed)){published=parsed.ToLocalTime().ToString("dd/MM HH:mm",CultureInfo.GetCultureInfo("fr-FR"));sort=parsed.ToUnixTimeSeconds();}
      if(title.Length>165)title=title.Substring(0,162)+"…";
      if(summary.Length>600)summary=summary.Substring(0,597)+"…";
      if(link.Length>500)link="";
      section.Items.Add(new NewsArticle{Title=title,Summary=summary,Url=link,Published=published,Source=source,Image=image,Sort=sort});
      if(section.Items.Count>=max)break;
     }
    }
   }
  }catch{}
  return section;
 }
 static string sharedRoot;
 static string SharedDir(string sub){
  string root=string.IsNullOrEmpty(sharedRoot)?"/opt/usr/home/owner/apps_rw/com.samsung.tv.quicklaunch/shared/trusted/":sharedRoot;
  string dir=System.IO.Path.Combine(root,sub);Directory.CreateDirectory(dir);return dir;
 }
 static string Hash(string value){using(var sha=System.Security.Cryptography.SHA1.Create())return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(value))).Replace("-","").Substring(0,20).ToLowerInvariant();}
 static string CacheImage(HttpClient client,string url,string sub){
  try{
   string dir=SharedDir(sub),key=Hash(url);
   foreach(var ext in new[]{".jpg",".png",".webp"}){string existing=System.IO.Path.Combine(dir,key+ext);if(File.Exists(existing))return existing;}
   using(var response=client.GetAsync(url).GetAwaiter().GetResult()){
    string type=response.Content.Headers.ContentType?.MediaType??"";
    if(!response.IsSuccessStatusCode||type.StartsWith("text/"))return "";
    var bytes=response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
    if(bytes.Length<256||bytes.Length>4000000)return "";
    bool jpg=bytes[0]==0xFF&&bytes[1]==0xD8,png=bytes[0]==0x89&&bytes[1]==0x50,webp=bytes[8]==(byte)'W'&&bytes[9]==(byte)'E';
    if(!jpg&&!png&&!webp)return "";
    type=jpg?"jpg":png?"png":"webp";
    string path=System.IO.Path.Combine(dir,key+(type.Contains("png")?".png":type.Contains("webp")?".webp":".jpg"));
    File.WriteAllBytes(path+".part",bytes);File.Move(path+".part",path,true);
    return path;
   }
  }catch{return "";}
 }
 static void PruneDir(string dir,HashSet<string> keep,int keepNewest){
  try{var files=new System.IO.DirectoryInfo(dir).GetFiles().OrderByDescending(file=>file.LastWriteTimeUtc).ToList();
   for(int i=keepNewest;i<files.Count;i++)if(!keep.Contains(files[i].Name))files[i].Delete();}catch{}
 }
 // ---- screensaver photos: Bing's daily images (French captions) plus random picks from a public archive of past ones ----
 class PhotoItem{public string Key="",File="",Caption="",Place="",Credit="",Added="";}
 static readonly object photoLock=new object();
 static void FetchPhotos(){
  lock(photoLock){try{using(var client=WebClient(15)){
   string dir=SharedDir("photos"),indexPath=System.IO.Path.Combine(dir,"index.json");
   var lib=new List<PhotoItem>();
   try{if(File.Exists(indexPath))lib=JsonSerializer.Deserialize<List<PhotoItem>>(File.ReadAllText(indexPath),new JsonSerializerOptions{IncludeFields=true})??new List<PhotoItem>();}catch{}
   lib=lib.Where(p=>p.File!=""&&File.Exists(p.File)).ToList();
   var have=new HashSet<string>(lib.Select(p=>p.Key));
   var fresh=new List<(string url,PhotoItem item)>();
   foreach(int idx in new[]{0,7}){
    try{
     using(var doc=JsonDocument.Parse(client.GetStringAsync("https://www.bing.com/HPImageArchive.aspx?format=js&idx="+idx+"&n=8&mkt=fr-FR").GetAwaiter().GetResult()))
      foreach(var im in doc.RootElement.GetProperty("images").EnumerateArray()){
       string ub=im.GetProperty("urlbase").GetString()??"",cr=im.GetProperty("copyright").GetString()??"";
       var m=Regex.Match(ub,@"OHR\.([A-Za-z0-9]+)_");if(!m.Success)continue;
       int cut=cr.LastIndexOf(" (©");
       fresh.Add(("https://www.bing.com"+ub+"_1920x1080.jpg",new PhotoItem{Key=m.Groups[1].Value,Caption=im.GetProperty("title").GetString()??"",Place=cut>0?cr.Substring(0,cut):cr,Credit=cut>0?cr.Substring(cut+2).TrimEnd(')'):""}));
      }
    }catch{}
   }
   try{
    using(var doc=JsonDocument.Parse(client.GetStringAsync("https://bing.npanuhin.me/FR/fr.json").GetAwaiter().GetResult())){
     var all=doc.RootElement.EnumerateArray().ToList();var rnd=new Random();
     for(int n=0;n<8&&all.Count>0;n++){
      var e=all[rnd.Next(all.Count)];
      string bu=e.TryGetProperty("bing_url",out var b)&&b.ValueKind==JsonValueKind.String?b.GetString():"";
      var m=Regex.Match(bu??"",@"OHR\.([A-Za-z0-9]+)_[A-Za-z]{2}-[A-Za-z]{2}\d+_UHD\.jpg$");if(!m.Success)continue;
      string S(string k)=>e.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():"";
      fresh.Add((bu.Replace("_UHD.jpg","_1920x1080.jpg"),new PhotoItem{Key=m.Groups[1].Value,Caption=S("caption"),Place=S("title"),Credit=S("copyright").TrimStart('©',' ')}));
     }
    }
   }catch{}
   int downloads=0;
   foreach(var f in fresh){
    if(downloads>=14||have.Contains(f.item.Key))continue;
    try{
     using(var response=client.GetAsync(f.url).GetAwaiter().GetResult()){
      if(!response.IsSuccessStatusCode||(response.Content.Headers.ContentType?.MediaType??"")!="image/jpeg")continue;
      var bytes=response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
      if(bytes.Length<20000||bytes.Length>4000000)continue;
      string path=System.IO.Path.Combine(dir,Hash(f.item.Key)+".jpg");
      File.WriteAllBytes(path+".part",bytes);File.Move(path+".part",path,true);
      f.item.File=path;f.item.Added=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);lib.Add(f.item);have.Add(f.item.Key);downloads++;
     }
    }catch{}
   }
   lib=lib.OrderByDescending(p=>p.Added,StringComparer.Ordinal).Take(80).ToList();
   File.WriteAllText(indexPath+".part",JsonSerializer.Serialize(lib,new JsonSerializerOptions{IncludeFields=true}));File.Move(indexPath+".part",indexPath,true);
   var keep=new HashSet<string>(lib.Select(p=>System.IO.Path.GetFileName(p.File)));keep.Add("index.json");
   foreach(var file in new System.IO.DirectoryInfo(dir).GetFiles())if(!keep.Contains(file.Name))try{file.Delete();}catch{}
   try{File.WriteAllText("/tmp/quiet-photos.txt",DateTime.UtcNow.ToString("o")+"\nlibrary="+lib.Count+"\nnew="+downloads+"\ncandidates="+fresh.Count+"\n");}catch{}
  }}catch{}}
 }
 // ---- full article on demand: body paragraphs and subheadings, plus the large photo ----
 static string FetchArticleJson(string url){
  var blocks=new List<string>();string image="";Uri uri;
  if(Uri.TryCreate(url,UriKind.Absolute,out uri)&&ArticleHostAllowed(url)){
   try{using(var client=WebClient(10)){
    string page=client.GetStringAsync(uri).GetAwaiter().GetResult();
    blocks=ExtractArticle(page);
    string og=WebUtility.HtmlDecode(MetaContent(page,"og:image"));
    if(og.StartsWith("http"))image=CacheImage(client,og,"article");
    PruneDir(SharedDir("article"),new HashSet<string>(),12);
   }}catch{}
  }
  return JsonSerializer.Serialize(new{Url=url,Blocks=blocks,Image=image});
 }
 static string MetaContent(string page,string property){
  var match=Regex.Match(page,"<meta[^>]+property=\""+Regex.Escape(property)+"\"[^>]+content=\"([^\"]+)\"");
  if(!match.Success)match=Regex.Match(page,"<meta[^>]+content=\"([^\"]+)\"[^>]+property=\""+Regex.Escape(property)+"\"");
  return match.Success?match.Groups[1].Value:"";
 }
 static string FindBlock(string page,string marker){
  int at=page.IndexOf(marker,StringComparison.Ordinal);if(at<0)return null;
  int start=page.LastIndexOf('<',at);if(start<0)return null;
  var tag=Regex.Match(page.Substring(start,Math.Min(40,page.Length-start)),@"^<(\w+)");if(!tag.Success)return null;
  int depth=0;
  foreach(Match match in new Regex("<(/?)"+tag.Groups[1].Value+@"\b[^>]*?(/?)>").Matches(page,start)){
   if(match.Groups[2].Value=="/")continue;
   depth+=match.Groups[1].Value=="/"?-1:1;
   if(depth==0)return page.Substring(start,match.Index+match.Length-start);
  }
  return page.Substring(start);
 }
 static List<string> ExtractArticle(string page){
  var blocks=new List<string>();string body=null;
  foreach(var marker in new[]{"class=\"c-body","itemprop=\"articleBody\"","class=\"article__body","class=\"article-body","streamfield article-body","class=\"postContent","class=\"entry-content"}){body=FindBlock(page,marker);if(body!=null)break;}
  if(body==null)return JsonLdArticle(page);
  body=Regex.Replace(body,@"<(figure|aside|script|style|button|iframe|noscript)\b.*?</\1>","",RegexOptions.Singleline);
  int total=0;
  foreach(Match match in Regex.Matches(body,@"<(p|h2|h3|li)\b[^>]*>(.*?)</\1>",RegexOptions.Singleline)){
   string kind=match.Groups[1].Value,inner=match.Groups[2].Value.Trim();
   if(kind=="p"&&Regex.IsMatch(inner,@"^<a\b[^>]*>.*</a>$",RegexOptions.Singleline))continue; // paragraph that is only a link to another article
   string text=CleanNewsText(inner);
   if(text.Length<2||Regex.IsMatch(text,"^(Lire aussi|À lire aussi|Article rédigé par|Publié le|Partager|Read more|Sign up|Subscribe)",RegexOptions.IgnoreCase))continue;
   if(Regex.IsMatch(text,"Akismet|is a website about|nonprofit newsroom|relies on readers|Community Guidelines|newsletter|Support (our|local|independent)|make a (donation|gift)|donate today",RegexOptions.IgnoreCase))continue;
   blocks.Add(kind.StartsWith("h")?"#"+text:kind=="li"?"• "+text:text);
   total+=text.Length;if(total>16000)break;
  }
  if(blocks.Count<2){var ld=JsonLdArticle(page);if(ld.Count>blocks.Count)return ld;}
  return blocks;
 }
 // Most news sites put the whole text in their schema.org data ("articleBody"); split it into readable paragraphs.
 static List<string> JsonLdArticle(string page){
  var blocks=new List<string>();string best="";
  foreach(Match m in Regex.Matches(page,@"<script[^>]+application/ld\+json[^>]*>(.*?)</script>",RegexOptions.Singleline)){
   try{using(var doc=JsonDocument.Parse(m.Groups[1].Value)){string b=FindArticleBody(doc.RootElement);if(b.Length>best.Length)best=b;}}catch{}
  }
  var paras=WebUtility.HtmlDecode(best).Split(new[]{"\n","<br>","<br/>","<br />","</p>"},StringSplitOptions.RemoveEmptyEntries).Select(CleanNewsText).Where(p=>p.Length>1).ToList();
  best=CleanNewsText(best);if(best.Length<200)return blocks;
  if(paras.Count<2){
   paras.Clear();var cur=new System.Text.StringBuilder();
   foreach(var sentence in Regex.Split(best,@"(?<=[.!?…»])\s+(?=[A-ZÀÂÉÈÊÎÔÛÇ«“""])")){
    cur.Append(cur.Length>0?" ":"").Append(sentence);
    if(cur.Length>=420){paras.Add(cur.ToString());cur.Clear();}
   }
   if(cur.Length>0)paras.Add(cur.ToString());
  }
  int total=0;foreach(var p in paras){blocks.Add(p);total+=p.Length;if(total>16000)break;}
  return blocks;
 }
 static string FindArticleBody(JsonElement e){
  string best="";
  if(e.ValueKind==JsonValueKind.Object){
   foreach(var prop in e.EnumerateObject()){
    if(prop.Name=="articleBody"&&prop.Value.ValueKind==JsonValueKind.String){string v=prop.Value.GetString()??"";if(v.Length>best.Length)best=v;}
    else if(prop.Value.ValueKind==JsonValueKind.Object||prop.Value.ValueKind==JsonValueKind.Array){string v=FindArticleBody(prop.Value);if(v.Length>best.Length)best=v;}
   }
  }else if(e.ValueKind==JsonValueKind.Array)foreach(var item in e.EnumerateArray()){string v=FindArticleBody(item);if(v.Length>best.Length)best=v;}
  return best;
 }
 static int ReplyArticle(string json){
  IntPtr c;int r=app_control_create(out c);if(r!=0)return r;
  try{
   r=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");
   if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_page","article");
   if(r==0)r=app_control_add_extra_data(c,"quiet_article",json);
   if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
   return r;
  }finally{app_control_destroy(c);}
 }
 // ---- electricity: daily kWh and cost for the last 30 days from Home Assistant long-term statistics (WebSocket only) ----
 static bool IsPrivateHost(string host){
  IPAddress ip;if(!IPAddress.TryParse(host,out ip))return host.EndsWith(".local");
  var b=ip.GetAddressBytes();return b.Length==4&&(b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1]>=16&&b[1]<=31);
 }
 static void WsSend(System.Net.WebSockets.ClientWebSocket ws,string text,System.Threading.CancellationToken ct){
  ws.SendAsync(new ArraySegment<byte>(System.Text.Encoding.UTF8.GetBytes(text)),System.Net.WebSockets.WebSocketMessageType.Text,true,ct).GetAwaiter().GetResult();
 }
 static string WsRecv(System.Net.WebSockets.ClientWebSocket ws,System.Threading.CancellationToken ct){
  var buffer=new byte[65536];using(var ms=new MemoryStream()){
   while(true){var r=ws.ReceiveAsync(new ArraySegment<byte>(buffer),ct).GetAwaiter().GetResult();ms.Write(buffer,0,r.Count);if(r.EndOfMessage||r.MessageType==System.Net.WebSockets.WebSocketMessageType.Close)break;}
   return System.Text.Encoding.UTF8.GetString(ms.ToArray());
  }
 }
 // Runs one authenticated WebSocket session against the first Home Assistant URL that answers.
 static T WithHaSocket<T>(Func<System.Net.WebSockets.ClientWebSocket,System.Threading.CancellationToken,T> work,int seconds) where T:class{
  LoadHaConfig();
  foreach(var b in haUrls){
   try{
    bool local=IsPrivateHost(new Uri(b).Host);
    using(var cts=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(seconds)))
    using(var ws=new System.Net.WebSockets.ClientWebSocket()){
     ws.Options.RemoteCertificateValidationCallback=(sender,cert,chain,errors)=>local||errors==System.Net.Security.SslPolicyErrors.None; // owner-authorised: local HA uses a self-signed certificate
     ws.ConnectAsync(new Uri((b.StartsWith("https")?"wss":"ws")+b.Substring(b.IndexOf("://",StringComparison.Ordinal))+"/api/websocket"),cts.Token).GetAwaiter().GetResult();
     WsRecv(ws,cts.Token);
     WsSend(ws,JsonSerializer.Serialize(new{type="auth",access_token=haToken}),cts.Token);
     if(!WsRecv(ws,cts.Token).Contains("auth_ok"))continue;
     var result=work(ws,cts.Token);
     if(result!=null)return result;
    }
   }catch{}
  }
  return null;
 }
 static string FetchEnergyJson(){
  return WithHaSocket((ws,ct)=>{
     WsSend(ws,"{\"id\":1,\"type\":\"recorder/list_statistic_ids\",\"statistic_type\":\"sum\"}",ct);
     var energyIds=new List<string>();var costIds=new List<string>();var fallbackEnergy=new List<string>();var fallbackCost=new List<string>();
     using(var doc=JsonDocument.Parse(WsRecv(ws,ct)))foreach(var st in doc.RootElement.GetProperty("result").EnumerateArray()){
      string id=st.GetProperty("statistic_id").GetString()??"";
      if(id.StartsWith("octopus_french:")&&id.Contains("_energy"))energyIds.Add(id);
      else if(id.StartsWith("octopus_french:")&&id.Contains("_cost"))costIds.Add(id);
      else if(id.StartsWith("sensor.linky_")&&id.EndsWith("_consommation"))fallbackEnergy.Add(id);
      else if(id.StartsWith("sensor.linky_")&&id.EndsWith("_cout"))fallbackCost.Add(id);
     }
     if(energyIds.Count==0){energyIds=fallbackEnergy;costIds=fallbackCost;}
     if(energyIds.Count==0)return null;
     string start=DateTime.Today.AddDays(-31).ToUniversalTime().ToString("o",CultureInfo.InvariantCulture);
     WsSend(ws,JsonSerializer.Serialize(new{id=2,type="recorder/statistics_during_period",start_time=start,statistic_ids=energyIds.Concat(costIds).ToArray(),period="day",types=new[]{"change"}}),ct);
     var kwh=new SortedDictionary<string,double>();var eur=new Dictionary<string,double>();
     using(var doc=JsonDocument.Parse(WsRecv(ws,ct)))foreach(var series in doc.RootElement.GetProperty("result").EnumerateObject()){
      bool isCost=costIds.Contains(series.Name);
      foreach(var row in series.Value.EnumerateArray()){
       if(!row.TryGetProperty("change",out var ch)||ch.ValueKind!=JsonValueKind.Number)continue;
       string day=DateTimeOffset.FromUnixTimeMilliseconds((long)row.GetProperty("start").GetDouble()).ToLocalTime().ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
       var target=isCost?eur:(IDictionary<string,double>)kwh;target[day]=(target.TryGetValue(day,out var prev)?prev:0)+ch.GetDouble();
      }
     }
     var days=kwh.Where(kv=>string.CompareOrdinal(kv.Key,DateTime.Today.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture))<0).Reverse().Take(30).Reverse()
      .Select(kv=>new{Date=kv.Key,Kwh=Math.Round(kv.Value,3),Eur=Math.Round(eur.TryGetValue(kv.Key,out var c)?c:0,3)}).ToList();
     return JsonSerializer.Serialize(days);
  },15);
 }
 // ---- media: what plays on the Apple TV, plus Plex "continue watching" and "on deck" read through Home Assistant ----
 const string plexClient="media_player.plex_plex_for_samsung_tv_2025";
 // Home Assistant can only read the Plex library through a Plex player it currently sees: the Apple TV's, else the TV's.
 static readonly string[] plexBrowsers={"media_player.plex_plex_for_apple_tv_apple_tv",plexClient};static string browseClient=plexClient;
 static bool PickPlexBrowser(){foreach(var e in plexBrowsers){string js=HaGet("/api/states/"+e);if(js==null)continue;try{using(var d=JsonDocument.Parse(js)){string st=Str(d.RootElement,"state");if(st!=""&&st!="unavailable"){browseClient=e;return true;}}}catch{}}return false;}
 static string Str(JsonElement el,string name){return el.ValueKind==JsonValueKind.Object&&el.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";}
 static double Num(JsonElement el,string name){return el.ValueKind==JsonValueKind.Object&&el.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.Number?v.GetDouble():0;}
 static byte[] HaGetBytes(string path){
  LoadHaConfig();
  foreach(var b in haUrls){try{using(var resp=HaClient().GetAsync(b+path).GetAwaiter().GetResult()){if(resp.IsSuccessStatusCode)return resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();}}catch{}}
  return null;
 }
 // Home Assistant image (Plex artwork, player artwork, robot map) cached once under a stable key in the shared folder Home reads.
 static string HaImage(string path,string sub,string key){
  try{
   string dir=SharedDir(sub);
   foreach(var ext in new[]{".jpg",".png"}){string existing=System.IO.Path.Combine(dir,key+ext);if(File.Exists(existing))return existing;}
   var bytes=HaGetBytes(path);
   if(bytes==null||bytes.Length<256||bytes.Length>8000000)return "";
   bool png=bytes[0]==0x89&&bytes[1]==0x50;
   string file=System.IO.Path.Combine(dir,key+(png?".png":".jpg"));
   File.WriteAllBytes(file+".part",bytes);File.Move(file+".part",file,true);
   return file;
  }catch{return "";}
 }
 static string BrowseMedia(System.Net.WebSockets.ClientWebSocket ws,System.Threading.CancellationToken ct,int id,string type,string contentId){
  string request=type==null?JsonSerializer.Serialize(new{id,type="media_player/browse_media",entity_id=browseClient})
   :JsonSerializer.Serialize(new{id,type="media_player/browse_media",entity_id=browseClient,media_content_type=type,media_content_id=contentId});
  WsSend(ws,request,ct);
  string reply=WsRecv(ws,ct);
  return reply.Contains("\"success\":true")?reply:null;
 }
 // YouTube on the Apple TV reports no artwork: the title is looked up once on YouTube and its thumbnail kept.
 static readonly Dictionary<string,DateTime> ytMiss=new Dictionary<string,DateTime>();
 static string YouTubeArt(string title,string artist){
  if(title=="")return "";
  string key=Hash("yt|"+title+"|"+artist),dir=SharedDir("now"),file=System.IO.Path.Combine(dir,key+".jpg");
  if(File.Exists(file))return file;
  lock(ytMiss){DateTime t;if(ytMiss.TryGetValue(key,out t)&&(DateTime.UtcNow-t).TotalMinutes<5)return "";ytMiss[key]=DateTime.UtcNow;if(ytMiss.Count>50)ytMiss.Clear();}
  try{
   var handler=new HttpClientHandler{AutomaticDecompression=System.Net.DecompressionMethods.GZip|System.Net.DecompressionMethods.Deflate};
   using(var client=new HttpClient(handler)){
    client.Timeout=TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.Add("User-Agent","Mozilla/5.0 (SMART-TV; Linux; Tizen 10.0)");
    client.DefaultRequestHeaders.Add("Cookie","SOCS=CAI");
    string page=client.GetStringAsync("https://www.youtube.com/results?search_query="+Uri.EscapeDataString((title+" "+artist).Trim())).GetAwaiter().GetResult();
    // The video whose title is the one playing, else the first result.
    Match m=null;string want=title.Trim().ToLowerInvariant();
    foreach(Match r in Regex.Matches(page,"\"videoRenderer\":\\{\"videoId\":\"([A-Za-z0-9_-]{11})\".{0,2000}?\"title\":\\{\"runs\":\\[\\{\"text\":\"((?:[^\"\\\\]|\\\\.)*)\"")){
     string t;try{t=JsonSerializer.Deserialize<string>("\""+r.Groups[2].Value+"\"")??"";}catch{t=r.Groups[2].Value;}
     if(t.Trim().ToLowerInvariant()==want){m=r;break;}
    }
    if(m==null)m=Regex.Match(page,"\"videoId\":\"([A-Za-z0-9_-]{11})\"");
    if(!m.Success){Tlog("youtube art no match");return "";}
    byte[] bytes=null;
    foreach(var size in new[]{"maxresdefault","hqdefault"}){
     try{bytes=client.GetByteArrayAsync("https://i.ytimg.com/vi/"+m.Groups[1].Value+"/"+size+".jpg").GetAwaiter().GetResult();}catch{bytes=null;}
     if(bytes!=null&&bytes.Length>2048)break;
    }
    if(bytes==null||bytes.Length<=2048)return "";
    File.WriteAllBytes(file+".part",bytes);File.Move(file+".part",file,true);
    bool music=WatchIsMusic(client,m.Groups[1].Value);lock(ytMusic){if(ytMusic.Count>100)ytMusic.Clear();ytMusic[key]=music;}
    try{string cat=SharedDir("ytcat");File.WriteAllText(System.IO.Path.Combine(cat,key),music?"1":"0");PruneDir(cat,new HashSet<string>{key},40);}catch{}
    Tlog("youtube art "+m.Groups[1].Value+" "+bytes.Length+(music?" music":""));
    return file;
   }
  }catch(Exception x){Tlog("youtube art "+x.GetType().Name);return "";}
 }
 // Music on YouTube: the video's own category (read once per video from its page), else words of the title or a
 // music channel ("Artist - Topic", VEVO).
 static readonly Dictionary<string,bool> ytMusic=new Dictionary<string,bool>();
 static bool YouTubeMusic(string title,string artist){
  if(Regex.IsMatch(title,@"\b(musique|music|playlist|lo-?fi|official audio|audio officiel|clip officiel|official music video|lyrics?|paroles)\b",RegexOptions.IgnoreCase)
   ||artist.EndsWith(" - Topic")||artist.IndexOf("VEVO",StringComparison.OrdinalIgnoreCase)>=0)return true;
  string key=Hash("yt|"+title+"|"+artist);
  lock(ytMusic){bool m;if(ytMusic.TryGetValue(key,out m))return m;}
  try{string f=System.IO.Path.Combine(SharedDir("ytcat"),key);if(File.Exists(f)){bool m=File.ReadAllText(f).Trim()=="1";lock(ytMusic)ytMusic[key]=m;return m;}}catch{}
  return false;
 }
 static bool WatchIsMusic(HttpClient client,string id){
  try{
   using(var resp=client.GetAsync("https://www.youtube.com/watch?v="+id,HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
   using(var reader=new StreamReader(resp.Content.ReadAsStream())){
    var buf=new char[65536];string tail="";int total=0;
    while(total<4000000){int n=reader.Read(buf,0,buf.Length);if(n<=0)break;total+=n;
     string chunk=tail+new string(buf,0,n);var c=Regex.Match(chunk,"\"category\":\"([^\"]+)\"");
     if(c.Success)return c.Groups[1].Value=="Music";
     tail=chunk.Length>64?chunk.Substring(chunk.Length-64):chunk;}
   }
  }catch(Exception x){Tlog("youtube category "+x.GetType().Name);}
  return false;
 }
 static object NowPlaying(){
  foreach(var entity in new[]{"media_player.appletv_appletv",plexClient}){
   string json=HaGet("/api/states/"+entity);if(json==null)continue;
   try{using(var doc=JsonDocument.Parse(json)){
    var root=doc.RootElement;string state=Str(root,"state");
    if(state!="playing"&&state!="paused")continue;
    var a=root.GetProperty("attributes");string title=Str(a,"media_title");if(title=="")continue;
    string sub=Str(a,"media_series_title");
    if(sub!=""){int season=(int)Num(a,"media_season"),episode=(int)Num(a,"media_episode");string ep=season>0&&episode>0?"S"+season.ToString("00")+"E"+episode.ToString("00"):"";title=sub;sub=ep!=""?ep+" · "+Str(a,"media_title"):Str(a,"media_title");}
    else sub=Str(a,"media_artist");
    string picture=Str(a,"entity_picture"),image="";
    if(picture.StartsWith("/api/")){var cache=Regex.Match(picture,"[?&]cache=([^&]+)");image=HaImage(picture,"now",Hash(entity+(cache.Success?cache.Groups[1].Value:picture)));PruneDir(SharedDir("now"),new HashSet<string>{System.IO.Path.GetFileName(image)},6);}
    bool youtube=Str(a,"app_id")=="com.google.ios.youtube";
    if(youtube&&!picture.StartsWith("/api/")){image=YouTubeArt(Str(a,"media_title"),Str(a,"media_artist"));if(image!="")PruneDir(SharedDir("now"),new HashSet<string>{System.IO.Path.GetFileName(image)},6);}
    return new{Source=entity.Contains("appletv")?"Apple TV":"Plex",App=Str(a,"app_name"),Music=Str(a,"media_content_type")=="music"||youtube&&YouTubeMusic(Str(a,"media_title"),Str(a,"media_artist"))||Regex.IsMatch(Str(a,"app_id"),@"^(com\.deezer\.|com\.apple\.Music|com\.spotify\.|com\.apple\.podcasts)"),Title=title,Sub=sub,State=state,Pos=Num(a,"media_position"),Dur=Num(a,"media_duration"),Updated=Str(a,"media_position_updated_at"),Image=image};
   }}catch{}
  }
  return null;
 }
 static string FetchMediaJson(bool hubs){
  var now=NowPlaying();
  List<Dictionary<string,string>> items=null;
  if(hubs){
   var raw=!PickPlexBrowser()?null:WithHaSocket((ws,ct)=>{
    string rootReply=BrowseMedia(ws,ct,1,null,null);if(rootReply==null)return null;
    string root;using(var doc=JsonDocument.Parse(rootReply))root=Str(doc.RootElement.GetProperty("result"),"media_content_id");
    if(root=="")return null;
    var list=new List<Dictionary<string,string>>();var seen=new HashSet<string>();int id=2;
    var hubList=new List<string>{"home.continue","home.ondeck","home.movies.recent","home.television.recent"};
    int recent=0;
    foreach(var hub in hubList){
     bool isRecent=hub.EndsWith(".recent");if(!isRecent&&list.Count>=8)continue;if(isRecent&&recent>=10)continue;
     string reply=BrowseMedia(ws,ct,id++,"hub",root+"/"+hub);if(reply==null)continue;
     using(var doc=JsonDocument.Parse(reply)){
      if(!doc.RootElement.GetProperty("result").TryGetProperty("children",out var children)||children.ValueKind!=JsonValueKind.Array)continue;
      foreach(var c in children.EnumerateArray()){
       string cid=Str(c,"media_content_id");if(cid==""||!seen.Add(cid.Split('?')[0]))continue;
       string title=Str(c,"title"),type=Str(c,"media_content_type"),sub="";
       var ep=Regex.Match(title,@"^(.*?) - (S\d+E\d+) - (.*)$");var movie=Regex.Match(title,@"^(.*) \((\d{4})\)$");
       if(ep.Success){title=ep.Groups[1].Value;sub=ep.Groups[2].Value+" · "+ep.Groups[3].Value;}
       else if(movie.Success){title=movie.Groups[1].Value;sub="Film · "+movie.Groups[2].Value;}
       else sub=type=="movie"?"Film":type=="episode"?"Épisode":"";
       list.Add(new Dictionary<string,string>{{"Id",cid},{"Type",type},{"Title",title},{"Sub",sub},{"Thumb",Str(c,"thumbnail")},{"Hub",isRecent?"recent":"continue"}});
       if(isRecent){if(++recent>=(hub.Contains("movies")?5:10))break;}else if(list.Count(x=>x["Hub"]=="continue")>=8)break;
      }
     }
    }
    return list;
   },20);
   if(raw!=null){
    Task.WaitAll(raw.Select(item=>Task.Run(()=>{string t=item["Thumb"];item["Image"]=t.StartsWith("/api/")?HaImage(t,"plex",Hash(t)):"";item.Remove("Thumb");})).ToArray());
    PruneDir(SharedDir("plex"),new HashSet<string>(raw.Select(item=>System.IO.Path.GetFileName(item["Image"]))),40);
    items=raw;
    try{File.WriteAllText(System.IO.Path.Combine(SharedDir("plex"),"hubs.json"),JsonSerializer.Serialize(raw));}catch{}
   }
   else{
    // No Plex player is reachable (Plex closed everywhere): keep showing the last lists.
    try{string cached=System.IO.Path.Combine(SharedDir("plex"),"hubs.json");if(File.Exists(cached))items=JsonSerializer.Deserialize<List<Dictionary<string,string>>>(File.ReadAllText(cached));}catch{}
   }
  }
  string atv="";try{string js=HaGet("/api/states/media_player.appletv_appletv");if(js!=null)using(var d=JsonDocument.Parse(js))atv=Str(d.RootElement,"state");}catch{}
  return JsonSerializer.Serialize(new{Now=now,Items=items,Atv=atv});
 }
 // Home opens the Plex app first; the client needs a few seconds before it accepts a play command.
 static void PlayOnPlex(string request){
  var parts=request.Split('\t');if(parts.Length<2||!parts[0].StartsWith("plex://"))return;
  string body=JsonSerializer.Serialize(new{entity_id=plexClient,media_content_id=parts[0],media_content_type=parts[1]});
  System.Threading.Thread.Sleep(5000);
  for(int attempt=0;attempt<8;attempt++){
   if(HaPost("/api/services/media_player/play_media",body))break;
   System.Threading.Thread.Sleep(3000);
  }
 }
 // ---- Félix: live map from the Roborock image entity, plus every Félix state and routine button ----
 static List<string[]> felixRooms;
 static List<string[]> FelixRooms(){
  if(felixRooms!=null&&felixRooms.Count>0)return felixRooms;
  var list=new List<string[]>();
  try{string reply=HaPostJson("/api/services/roborock/get_maps?return_response","{\"entity_id\":\"vacuum.felix\"}");
   if(reply!=null)using(var doc=JsonDocument.Parse(reply)){
    var maps=doc.RootElement.GetProperty("service_response").GetProperty("vacuum.felix").GetProperty("maps");
    if(maps.GetArrayLength()>0&&maps[0].TryGetProperty("rooms",out var rooms))foreach(var r in rooms.EnumerateObject())list.Add(new[]{r.Name,r.Value.GetString()??r.Name});
   }}catch{}
  felixRooms=list;return list;
 }
 static DateTime felixForced=DateTime.MinValue;
 // The map entity is renamed by the Roborock integration (firmware update 2026-12: image.felix_map_0 became
 // image.salon_felix_bel_air, named after the map), so it is looked up: an available "Félix …" image, the selected map first.
 static volatile string felixMap="image.salon_felix_bel_air"; // current name, used until the first lookup
 static string FetchFelixJson(bool live){
  // While Félix works, ask Home Assistant to re-read the robot (at most every 16 s) so the map follows him closely.
  if(live&&(DateTime.UtcNow-felixForced).TotalSeconds>=16){felixForced=DateTime.UtcNow;HaPost("/api/services/homeassistant/update_entity","{\"entity_id\":[\"vacuum.felix\",\""+felixMap+"\"]}");System.Threading.Thread.Sleep(1500);}
  var all=HaAllStates();if(all==null)return null;
  var states=new Dictionary<string,string>();var buttons=new List<string[]>();string stamp="",selected="";var maps=new List<string[]>();
  try{using(var doc=all)foreach(var s in doc.RootElement.EnumerateArray()){
   string id=Str(s,"entity_id");
   if(id.StartsWith("image.")){string st=Str(s,"state"),name=s.TryGetProperty("attributes",out var at)?Str(at,"friendly_name"):"";
    if(name.StartsWith("Félix")&&st!=""&&st!="unavailable"&&st!="unknown")maps.Add(new[]{id,name,st});}
   else if(id=="select.felix_carte_selectionnee")selected=Str(s,"state").Trim();
   else if(id.StartsWith("button.felix_")){string name=Str(s.GetProperty("attributes"),"friendly_name");if(name.StartsWith("Félix "))name=name.Substring(6);buttons.Add(new[]{id,name});}
   else if(id=="vacuum.felix"||id.StartsWith("sensor.felix_")||id.StartsWith("binary_sensor.felix_"))states[id]=Str(s,"state");
  }}catch{return null;}
  var pick=maps.FirstOrDefault(m=>selected!=""&&m[1].Contains(selected))??maps.FirstOrDefault(m=>m[0]==felixMap)??maps.FirstOrDefault();
  if(pick!=null){if(felixMap!=pick[0])Tlog("felix map "+pick[0]);felixMap=pick[0];stamp=pick[2];}
  string map=stamp==""?"":HaImage("/api/image_proxy/"+felixMap,"felix","map-"+Hash(felixMap+stamp));
  PruneDir(SharedDir("felix"),new HashSet<string>{System.IO.Path.GetFileName(map)},2);
  return JsonSerializer.Serialize(new{Map=map,Stamp=stamp,States=states,Buttons=buttons,Rooms=FelixRooms()});
 }
 static int ReplyExtra(string media,string felix,string series=null,string facts=null,string mobility=null,string rain=null,string basemap=null,string find=null){
  if(media==null&&felix==null&&series==null&&facts==null&&mobility==null&&rain==null&&basemap==null&&find==null)return 0;
  IntPtr c;int r=app_control_create(out c);if(r!=0)return r;
  try{
   r=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");
   if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_page","extra");
   if(r==0&&media!=null)r=app_control_add_extra_data(c,"quiet_media",media);
   if(r==0&&felix!=null)r=app_control_add_extra_data(c,"quiet_felix",felix);
   if(r==0&&series!=null)r=app_control_add_extra_data(c,"quiet_series",series);
   if(r==0&&facts!=null)r=app_control_add_extra_data(c,"quiet_facts",facts);
   if(r==0&&mobility!=null)r=app_control_add_extra_data(c,"quiet_mobility",mobility);
   if(r==0&&rain!=null)r=app_control_add_extra_data(c,"quiet_rain",rain);
   if(r==0&&basemap!=null)r=app_control_add_extra_data(c,"quiet_basemap",basemap);
   if(r==0&&find!=null)r=app_control_add_extra_data(c,"quiet_find",find);
   if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
   return r;
  }finally{app_control_destroy(c);}
 }
 // ---- live market quotes (Yahoo Finance chart endpoint, no key): last price, previous close, intraday points ----
 static List<MarketQuote> FetchMarkets(){
  var list=new List<MarketQuote>();
  var symbols=new[]{new[]{"^FCHI","CAC 40"},new[]{"^STOXX50E","Euro Stoxx 50"},new[]{"^GSPC","S&P 500"},new[]{"QQQ","QQQ · Nasdaq 100"},
   new[]{"NVDA","NVIDIA"},new[]{"AMD","AMD"},new[]{"MU","Micron"},new[]{"SNDK","SanDisk"},new[]{"GOOGL","Alphabet (Google)"},new[]{"AAPL","Apple"},
   new[]{"GC=F","Or · once"},new[]{"HG=F","Cuivre · livre"},new[]{"EURUSD=X","EUR/USD"}};
  try{using(var client=WebClient(8)){
   var tasks=symbols.Select(symbol=>Task.Run(()=>{
    try{
     string json=client.GetStringAsync("https://query1.finance.yahoo.com/v8/finance/chart/"+Uri.EscapeDataString(symbol[0])+"?range=1d&interval=5m").GetAwaiter().GetResult();
     using(var doc=JsonDocument.Parse(json)){
      var result=doc.RootElement.GetProperty("chart").GetProperty("result")[0];var meta=result.GetProperty("meta");
      var quote=new MarketQuote{Symbol=symbol[0],Name=symbol[1],Price=meta.GetProperty("regularMarketPrice").GetDouble()};
      if(meta.TryGetProperty("chartPreviousClose",out var previous)&&previous.ValueKind==JsonValueKind.Number)quote.Previous=previous.GetDouble();
      if(meta.TryGetProperty("regularMarketTime",out var time)&&time.ValueKind==JsonValueKind.Number)quote.Time=time.GetInt64();
      double Num(string k){return meta.TryGetProperty(k,out var v)&&v.ValueKind==JsonValueKind.Number?v.GetDouble():0;}
      quote.DayHigh=Num("regularMarketDayHigh");quote.DayLow=Num("regularMarketDayLow");quote.YearHigh=Num("fiftyTwoWeekHigh");quote.YearLow=Num("fiftyTwoWeekLow");quote.Volume=Num("regularMarketVolume");
      quote.Exchange=meta.TryGetProperty("fullExchangeName",out var ex)&&ex.ValueKind==JsonValueKind.String?ex.GetString()??"":"";quote.Currency=meta.TryGetProperty("currency",out var cu)&&cu.ValueKind==JsonValueKind.String?cu.GetString()??"":"";
      try{foreach(var o in result.GetProperty("indicators").GetProperty("quote")[0].GetProperty("open").EnumerateArray())if(o.ValueKind==JsonValueKind.Number){quote.Open=o.GetDouble();break;}}catch{}
      if(meta.TryGetProperty("currentTradingPeriod",out var period)&&period.TryGetProperty("regular",out var regular)&&regular.TryGetProperty("start",out var rs)&&regular.TryGetProperty("end",out var re)&&rs.ValueKind==JsonValueKind.Number&&re.ValueKind==JsonValueKind.Number){quote.Start=rs.GetInt64();quote.End=re.GetInt64();}
      if(result.TryGetProperty("indicators",out var indicators)){
       var closes=indicators.GetProperty("quote")[0].GetProperty("close");bool hasTimes=result.TryGetProperty("timestamp",out var stamps)&&stamps.GetArrayLength()==closes.GetArrayLength();
       for(int i=0;i<closes.GetArrayLength();i++)if(closes[i].ValueKind==JsonValueKind.Number){quote.Points.Add(Math.Round(closes[i].GetDouble(),5));if(hasTimes)quote.Times.Add(stamps[i].GetInt64());}
      }
      return quote;
     }
    }catch{return null;}
   })).ToArray();
   Task.WaitAll(tasks);
   foreach(var task in tasks)if(task.Result!=null)list.Add(task.Result); // keeps the order above
  }}catch{}
  if(list.Count>0){lock(marketLock){if(marketCache!=null&&list.Count<symbols.Length)list=symbols.Select(sy=>list.FirstOrDefault(x=>x.Symbol==sy[0])??marketCache.FirstOrDefault(x=>x.Symbol==sy[0])).Where(x=>x!=null).ToList();marketCache=list;marketAt=DateTime.UtcNow;}
   try{string f=System.IO.Path.Combine(SharedDir("bourse"),"quotes.json");File.WriteAllText(f+".part",JsonSerializer.Serialize(list,new JsonSerializerOptions{IncludeFields=true}));File.Move(f+".part",f,true);}catch{}}
  return list;
 }
 // Last quotes for the panel: memory first, then the copy on disk (shown at once while fresh ones load).
 static readonly object marketLock=new object();static List<MarketQuote> marketCache;static DateTime marketAt=DateTime.MinValue;
 static List<MarketQuote> CachedMarkets(){
  lock(marketLock){if(marketCache!=null)return marketCache;}
  try{var l=JsonSerializer.Deserialize<List<MarketQuote>>(File.ReadAllText(System.IO.Path.Combine(SharedDir("bourse"),"quotes.json")),new JsonSerializerOptions{IncludeFields=true});
   if(l!=null&&l.Count>0)lock(marketLock){if(marketCache==null){marketCache=l;marketAt=DateTime.MinValue;}return marketCache;}}catch{}
  return null;
 }
 static double MarketAge(){lock(marketLock)return (DateTime.UtcNow-marketAt).TotalSeconds;}
 // ---- price history for the chart scales: "SYMBOL|range" with range 5d, 1mo, 6mo, 1y or max ----
 static readonly Dictionary<string,string> seriesInterval=new Dictionary<string,string>{{"1d","5m"},{"5d","30m"},{"1mo","60m"},{"3mo","1d"},{"6mo","1d"},{"ytd","1d"},{"1y","1d"},{"5y","1wk"},{"max","1mo"}};
 static readonly HashSet<string> seriesSymbols=new HashSet<string>{"^FCHI","^STOXX50E","^GSPC","QQQ","NVDA","AMD","MU","SNDK","GOOGL","AAPL","GC=F","HG=F","EURUSD=X"};
 static readonly Dictionary<string,Tuple<MarketQuote,DateTime>> seriesMemo=new Dictionary<string,Tuple<MarketQuote,DateTime>>();
 static string FetchSeriesJson(string request){
  var parts=request.Split('|');if(parts.Length!=2||!seriesSymbols.Contains(parts[0])||!seriesInterval.ContainsKey(parts[1]))return null;
  var q=FetchSeries(parts[0],parts[1]);
  return JsonSerializer.Serialize(new{Symbol=parts[0],Range=parts[1],Price=q?.Price??0.0,Previous=q?.Previous??0.0,Points=(IEnumerable<double>)q?.Points??new double[0],Times=(IEnumerable<long>)q?.Times??new long[0]});
 }
 // History of one quote for a scale (kept 5 minutes for the week, 15 for longer scales); null when Yahoo fails.
 static MarketQuote FetchSeries(string symbol,string range){
  if(!seriesSymbols.Contains(symbol)||!seriesInterval.ContainsKey(range))return null;
  string key=symbol+"|"+range;
  lock(seriesMemo){if(seriesMemo.TryGetValue(key,out var memo)&&(DateTime.UtcNow-memo.Item2).TotalMinutes<(range=="5d"?5:15))return memo.Item1;}
  try{using(var client=WebClient(12)){
   string json=client.GetStringAsync("https://query1.finance.yahoo.com/v8/finance/chart/"+Uri.EscapeDataString(symbol)+"?range="+range+"&interval="+seriesInterval[range]).GetAwaiter().GetResult();
   using(var doc=JsonDocument.Parse(json)){
    var result=doc.RootElement.GetProperty("chart").GetProperty("result")[0];var meta=result.GetProperty("meta");
    var points=new List<double>();var times=new List<long>();
    var closes=result.GetProperty("indicators").GetProperty("quote")[0].GetProperty("close");bool hasTimes=result.TryGetProperty("timestamp",out var stamps)&&stamps.GetArrayLength()==closes.GetArrayLength();
    for(int i=0;i<closes.GetArrayLength();i++)if(closes[i].ValueKind==JsonValueKind.Number&&hasTimes){points.Add(Math.Round(closes[i].GetDouble(),5));times.Add(stamps[i].GetInt64());}
    double previous=meta.TryGetProperty("chartPreviousClose",out var pc)&&pc.ValueKind==JsonValueKind.Number?pc.GetDouble():points.Count>0?points[0]:0;
    if(range=="max"&&points.Count>0)previous=points[0];
    var q=new MarketQuote{Symbol=symbol,Price=meta.GetProperty("regularMarketPrice").GetDouble(),Previous=previous,Points=points,Times=times};
    if(meta.TryGetProperty("regularMarketTime",out var rt)&&rt.ValueKind==JsonValueKind.Number)q.Time=rt.GetInt64();
    if(points.Count<2)return null;
    lock(seriesMemo){if(seriesMemo.Count>40)seriesMemo.Clear();seriesMemo[key]=Tuple.Create(q,DateTime.UtcNow);}
    return q;
   }
  }}catch{return null;}
 }
 // ---- "Le saviez-vous ?" anecdotes from French Wikipedia: today's plus last year's archive, cached a day in the shared folder ----
 static List<string> WikiAnecdotes(HttpClient client,string page){
  var list=new List<string>();
  try{
   string json=client.GetStringAsync("https://fr.wikipedia.org/w/api.php?action=parse&format=json&prop=text&formatversion=2&page="+Uri.EscapeDataString(page)).GetAwaiter().GetResult();
   using(var doc=JsonDocument.Parse(json)){
    if(!doc.RootElement.TryGetProperty("parse",out var parse))return list;
    string text=Regex.Replace(parse.GetProperty("text").GetString()??"","<(figure|figcaption)\\b.*?</\\1>|<div class=\"thumb.*?</div>\\s*</div>","",RegexOptions.Singleline);
    foreach(Match m in Regex.Matches(text,"<li>(.*?)</li>",RegexOptions.Singleline)){
     string t=CleanNewsText(m.Groups[1].Value);
     int cut=t.IndexOf(" présente ",StringComparison.Ordinal);if(cut<0)cut=t.IndexOf("présente ",StringComparison.Ordinal);if(cut>0)t=t.Substring(0,cut).Trim();
     t=Regex.Replace(t,"\\s*\\((photo|illustration|dessin|image|carte|portrait|gravure|tableau|statue|affiche|peinture|vidéo|schéma|photographie|sculpture|logo|plan|croquis|timbre|caricature)[^)]{0,20}\\)","");
     t=Regex.Replace(t,"\\s+"," ").Trim();
     if(t.Length>=40&&t.Length<=260&&(t.EndsWith(".")||t.EndsWith("?")||t.EndsWith("!")||t.EndsWith("»")))list.Add(t);
    }
   }
  }catch{}
  return list;
 }
 static string FetchFactsJson(){
  string cache=System.IO.Path.Combine(SharedDir("data"),"anecdotes.json");
  try{if(File.Exists(cache)&&(DateTime.UtcNow-File.GetLastWriteTimeUtc(cache)).TotalHours<20)return Pick(JsonSerializer.Deserialize<List<string>>(File.ReadAllText(cache)));}catch{}
  var all=new List<string>();
  try{using(var client=WebClient(20)){
   all.AddRange(WikiAnecdotes(client,"Wikipédia:Le saviez-vous ?/Anecdotes sur l'accueil"));
   int year=DateTime.Now.Year;
   foreach(int y in new[]{year,year-1}){var a=WikiAnecdotes(client,"Wikipédia:Le saviez-vous ?/Archives/"+y);all.AddRange(a);if(all.Count>300)break;}
  }}catch{}
  all=all.Distinct().ToList();
  if(all.Count<10)return null;
  try{File.WriteAllText(cache,JsonSerializer.Serialize(all));}catch{}
  return Pick(all);
 }
 // The most recent anecdotes first, then a random sample of the archive.
 static string Pick(List<string> all){
  if(all==null||all.Count==0)return null;
  var rnd=new Random();var head=all.Take(6).ToList();var rest=all.Skip(6).OrderBy(_=>rnd.Next()).Take(54);
  return JsonSerializer.Serialize(head.Concat(rest).ToList());
 }
 static string ChildValue(XElement parent,params string[] names){
  foreach(string name in names){
   var child=parent.Elements().FirstOrDefault(element=>element.Name.LocalName==name);
   if(child!=null){string value=(string)child.Attribute("href")??child.Value;if(value!="")return value.Trim();}
  }
  return "";
 }
 static string CleanNewsText(string value){
  if(string.IsNullOrWhiteSpace(value))return "";
  string text=WebUtility.HtmlDecode(value);
  text=Regex.Replace(text,"<[^>]*>"," ");
  return Regex.Replace(text,"\\s+"," ").Trim();
 }
 static int LaunchHome(WeatherSummary weather,MetroSummary metro,TrafficSummary traffic,NewsSummary news,string linesJson,string marketsJson,string energyJson){
  IntPtr c;int result=app_control_create(out c);if(result!=0)return result;
  try{
   result=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");
   if(result==0)result=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(result==0&&(weather!=null||metro!=null||traffic!=null||news!=null||linesJson!=null||marketsJson!=null||energyJson!=null))result=app_control_add_extra_data(c,"quiet_page","data");
   if(result==0&&weather!=null)result=app_control_add_extra_data(c,"quiet_temperature",weather.Temperature);
   if(result==0&&weather!=null)result=app_control_add_extra_data(c,"quiet_condition",weather.Condition);
   if(result==0&&weather!=null)result=app_control_add_extra_data(c,"quiet_high",weather.High);
   if(result==0&&weather!=null)result=app_control_add_extra_data(c,"quiet_low",weather.Low);
   if(result==0&&weather!=null)result=app_control_add_extra_data(c,"quiet_weather_code",weather.Code.ToString(CultureInfo.InvariantCulture));
   if(result==0&&weather!=null)result=app_control_add_extra_data(c,"quiet_forecast",JsonSerializer.Serialize(weather.Days,new JsonSerializerOptions{IncludeFields=true}));
   if(result==0&&weather!=null)result=app_control_add_extra_data(c,"quiet_hours",JsonSerializer.Serialize(weather.Hours,new JsonSerializerOptions{IncludeFields=true}));
   if(result==0&&metro!=null)result=app_control_add_extra_data(c,"quiet_metro",JsonSerializer.Serialize(metro,new JsonSerializerOptions{IncludeFields=true}));
   if(result==0&&traffic!=null)result=app_control_add_extra_data(c,"quiet_traffic",JsonSerializer.Serialize(traffic,new JsonSerializerOptions{IncludeFields=true}));
   if(result==0&&news!=null)result=app_control_add_extra_data(c,"quiet_news",JsonSerializer.Serialize(news,new JsonSerializerOptions{IncludeFields=true}));
   if(result==0&&linesJson!=null)result=app_control_add_extra_data(c,"quiet_lines",linesJson);
   if(result==0&&marketsJson!=null)result=app_control_add_extra_data(c,"quiet_markets",marketsJson);
   if(result==0&&energyJson!=null)result=app_control_add_extra_data(c,"quiet_energy",energyJson);
   if(result==0)result=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
   return result;
  }finally{app_control_destroy(c);}
 }
 public static void Main(string[] args){using(var app=new QuickLaunch())app.Run(args);}
}
