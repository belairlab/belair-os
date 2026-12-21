using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;

// Recettes (page 12): the home recipe book, fetched by the helper. A grid of photos, 18 a page; OK opens the recipe
// full screen: the ingredients, then one step per page in large type (◀ ▶), Retour back to the grid.
public sealed partial class QuietHome {
 sealed class RecipeItem { public string Id="",Title="",Category="",Image="",Yield=""; public int Minutes,Servings; public bool Thermo,Fav; }
 readonly List<RecipeItem> recipes=new List<RecipeItem>();bool recipesLoaded;string recipesError="";DateTime lastRecipesRequest=DateTime.MinValue;
 int recipePage;const int recCols=6,recRows=3,recPerPage=recCols*recRows;
 bool recipeOpen,recipeLoading;string recipeId="",recipeIntro="",recipeImage="",recipeError="";int recipeStep;
 readonly List<string> recipeIng=new List<string>();readonly List<string[]> recipeSteps=new List<string[]>();
 // Photo cropped to fill w×h without stretching: the image's own size is read from the file (JPEG, PNG, WebP), the
 // view is scaled to cover the box and centred; the parent clips. (The TV stretched WebP files given a fitting mode.)
 static readonly Dictionary<string,int[]> imageDims=new Dictionary<string,int[]>();
 static bool ImageDims(string path,out int w,out int h){
  w=h=0;
  lock(imageDims){if(imageDims.TryGetValue(path,out var c)){w=c[0];h=c[1];return w>0;}}
  try{
   byte[] b=new byte[65536];int n;using(var fs=System.IO.File.OpenRead(path))n=fs.Read(b,0,b.Length);
   if(n>24&&b[0]==0x89&&b[1]==0x50){w=(b[16]<<24)|(b[17]<<16)|(b[18]<<8)|b[19];h=(b[20]<<24)|(b[21]<<16)|(b[22]<<8)|b[23];}
   else if(n>30&&b[0]==(byte)'R'&&b[8]==(byte)'W'&&b[9]==(byte)'E'){
    string k=System.Text.Encoding.ASCII.GetString(b,12,4);
    if(k=="VP8 "){w=(b[26]|(b[27]<<8))&0x3fff;h=(b[28]|(b[29]<<8))&0x3fff;}
    else if(k=="VP8L"){w=1+(((b[22]&0x3F)<<8)|b[21]);h=1+(((b[24]&0xF)<<10)|(b[23]<<2)|((b[22]&0xC0)>>6));}
    else if(k=="VP8X"){w=1+(b[24]|(b[25]<<8)|(b[26]<<16));h=1+(b[27]|(b[28]<<8)|(b[29]<<16));}}
   else if(n>4&&b[0]==0xFF&&b[1]==0xD8){
    int i=2;while(i+9<n){if(b[i]!=0xFF){i++;continue;}int m=b[i+1];if(m==0xD8||m==0x01||(m>=0xD0&&m<=0xD7)){i+=2;continue;}
     int len=(b[i+2]<<8)|b[i+3];if(m>=0xC0&&m<=0xCF&&m!=0xC4&&m!=0xC8&&m!=0xCC){h=(b[i+5]<<8)|b[i+6];w=(b[i+7]<<8)|b[i+8];break;}i+=2+len;}}
  }catch{}
  if(w<=0||h<=0){w=h=0;}
  lock(imageDims)imageDims[path]=new[]{w,h};
  return w>0;
 }
 static ImageView CoverImage(string path,int w,int h){
  if(!ImageDims(path,out int iw,out int ih))
   return new ImageView{ResourceUrl=path,Size2D=new Size2D(w,h),DesiredWidth=w,DesiredHeight=h,FittingMode=FittingModeType.ScaleToFill,SamplingMode=SamplingModeType.BoxThenLanczos};
  double s=Math.Max((double)w/iw,(double)h/ih);int vw=(int)Math.Ceiling(iw*s),vh=(int)Math.Ceiling(ih*s);
  return new ImageView{ResourceUrl=path,Position2D=new Position2D((w-vw)/2,(h-vh)/2),Size2D=new Size2D(vw,vh),DesiredWidth=vw,DesiredHeight=vh,SamplingMode=SamplingModeType.BoxThenLanczos};
 }
 void RequestRecipes(string what){
  if(isPaused)return;
  IntPtr c;int r=app_control_create(out c);
  if(r==0){try{
   r=app_control_set_app_id(c,"com.samsung.tv.quicklaunch");
   if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_recipes_request",what);
   if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
  }finally{app_control_destroy(c);}}
 }
 static string RecipeDuration(int min){return min<=0?"":min<60?min+" min":min/60+" h"+(min%60>0?" "+(min%60).ToString("00"):"");}
 static string RecipeMeta(RecipeItem it){
  var parts=new List<string>();string d=RecipeDuration(it.Minutes);if(d!="")parts.Add(d);if(it.Category!="")parts.Add(it.Category);
  return string.Join(" · ",parts);
 }
 void ReceiveRecipes(string json){
  try{using(var doc=JsonDocument.Parse(json)){var root=doc.RootElement;
   recipesError=JStr(root,"Error");
   if(root.TryGetProperty("Items",out var items)&&items.ValueKind==JsonValueKind.Array){
    var list=new List<RecipeItem>();
    foreach(var it in items.EnumerateArray())list.Add(new RecipeItem{Id=JStr(it,"Id"),Title=JStr(it,"Title"),Category=JStr(it,"Category"),Image=JStr(it,"Image"),Yield=JStr(it,"Yield"),
     Minutes=(int)JNum(it,"Minutes"),Servings=(int)JNum(it,"Servings"),Thermo=it.TryGetProperty("Thermo",out var t)&&t.ValueKind==JsonValueKind.True,Fav=it.TryGetProperty("Fav",out var f)&&f.ValueKind==JsonValueKind.True});
    recipes.Clear();recipes.AddRange(list);recipesLoaded=true;}
  }}catch{recipesError="Le carnet de recettes ne répond pas.";}
  recipePage=Math.Max(0,Math.Min(recipePage,(recipes.Count-1)/recPerPage));
  if(page==12&&!recipeOpen&&editing=="")RebuildKeepFocus();
 }
 void ReceiveRecipe(string json){
  try{using(var doc=JsonDocument.Parse(json)){var root=doc.RootElement;
   if(JStr(root,"Id")!=recipeId)return;
   recipeLoading=false;recipeError=JStr(root,"Error");recipeIntro=JStr(root,"Intro");string img=JStr(root,"Image");if(img!="")recipeImage=img;
   recipeIng.Clear();recipeSteps.Clear();
   if(root.TryGetProperty("Ingredients",out var ia)&&ia.ValueKind==JsonValueKind.Array)foreach(var i in ia.EnumerateArray())if(i.ValueKind==JsonValueKind.String)recipeIng.Add(i.GetString());
   if(root.TryGetProperty("Steps",out var sa)&&sa.ValueKind==JsonValueKind.Array)foreach(var s in sa.EnumerateArray())if(s.ValueKind==JsonValueKind.Array&&s.GetArrayLength()==2)recipeSteps.Add(new[]{s[0].GetString()??"",s[1].GetString()??""});
  }}catch{recipeLoading=false;recipeError="Recette illisible.";}
  if(page==12&&recipeOpen)BuildPage();
 }
 void BuildRecipes(){
  bool stale=!recipesLoaded||DateTime.Now-lastRecipesRequest>=TimeSpan.FromMinutes(10);
  if(stale&&DateTime.Now-lastRecipesRequest>=TimeSpan.FromSeconds(15)){lastRecipesRequest=DateTime.Now;RequestRecipes(recipesLoaded?"fresh":"list");}
  int pages=Math.Max(1,(recipes.Count+recPerPage-1)/recPerPage);recipePage=Math.Max(0,Math.Min(recipePage,pages-1));
  var src=Text("Carnet de recettes"+(recipes.Count>0?" · "+recipes.Count+" recettes":"")+(pages>1?" · page "+(recipePage+1)+" / "+pages:""),900,214,940,36,19,muted,"Medium");src.HorizontalAlignment=HorizontalAlignment.End;
  if(recipes.Count==0){
   Text(recipesLoaded?(recipesError!=""?recipesError:"Aucune recette dans le carnet."):recipesError!=""?recipesError:"Chargement du carnet de recettes…",86,290,1600,50,26,muted,"Medium");return;}
  // one tile per recipe (photo, then the title on two lines and the time), so the focus shadow never covers a title
  int cw=268,ch=140,th=ch+94,gx=28,x0=(1920-(recCols*cw+(recCols-1)*gx))/2;
  for(int n=0;n<recPerPage;n++){int i=recipePage*recPerPage+n;if(i>=recipes.Count)break;var it=recipes[i];
   int row=n/recCols,col=n%recCols,x=x0+col*(cw+gx),y=258+row*250;
   var card=Panel(x+cw/2,y+th/2,cw,th,dark?new Color(.13f,.14f,.18f,1):new Color(1,1,1,.92f),18);card.PivotPoint=new Position(.5f,.5f,.5f);card.PositionUsesPivotPoint=true;card.ClippingMode=ClippingModeType.ClipChildren;
   if(it.Image!=""&&System.IO.File.Exists(it.Image)){var pic=new View{Size2D=new Size2D(cw,ch),ClippingMode=ClippingModeType.ClipChildren};pic.Add(CoverImage(it.Image,cw,ch));card.Add(pic);}
   else{var ph=Label("CUISINE",0,0,cw,ch,26,muted,"Semibold");ph.HorizontalAlignment=HorizontalAlignment.Center;card.Add(ph);}
   if(it.Fav){var chip=new View{Position2D=new Position2D(10,10),Size2D=new Size2D(86,28),BackgroundColor=accent,CornerRadius=new Vector4(14,14,14,14)};var ct=Label("FAVORI",0,0,86,28,13,white,"Semibold");ct.HorizontalAlignment=HorizontalAlignment.Center;chip.Add(ct);card.Add(chip);}
   var title=Label(it.Title,14,ch+8,cw-28,50,19,ink,"Semibold");title.MultiLine=true;title.LineWrapMode=LineWrapMode.Word;title.Ellipsis=true;title.VerticalAlignment=VerticalAlignment.Top;card.Add(title);
   string meta=RecipeMeta(it);card.Add(Label(meta,14,ch+60,cw-28,24,15,muted,"Medium"));
   slots.Add(new Slot{Card=card,Name=it.Title,Action="recipe:"+it.Id,Description=(meta!=""?meta+" · ":"")+(it.Thermo?"Thermomix · ":"")+"OK pour la recette",Row=row,X=x,Y=y,W=cw,H=th});}
 }
 void OpenRecipe(string id){
  var it=recipes.FirstOrDefault(r=>r.Id==id);if(it==null)return;
  recipeOpen=true;recipeId=id;recipeStep=0;recipeLoading=true;recipeError="";recipeIntro="";recipeImage=it.Image;recipeIng.Clear();recipeSteps.Clear();
  RequestRecipes("id:"+id);BuildPage();WriteState("recipe_opened");
 }
 void CloseRecipe(){
  string keep="recipe:"+recipeId;recipeOpen=false;BuildPage();
  for(int i=0;i<slots.Count;i++)if(slots[i].Action==keep){selected=i;area=1;UpdateFocus(false);break;}
 }
 void BuildRecipeDetail(){
  var it=recipes.FirstOrDefault(r=>r.Id==recipeId)??new RecipeItem{Title=""};
  Add(new View{Size2D=new Size2D(1920,1080),BackgroundColor=dark?new Color(.05f,.06f,.09f,.97f):new Color(.95f,.95f,.97f,.98f)});
  var panel=Panel(60,48,1800,984,Sf(.99f,.99f,1,1),30);
  int pw=620;
  var frame=new View{Position2D=new Position2D(40,40),Size2D=new Size2D(pw,pw),BackgroundColor=Sf(.92f,.93f,.95f,1),CornerRadius=new Vector4(24,24,24,24),ClippingMode=ClippingModeType.ClipChildren};
  if(recipeImage!=""&&System.IO.File.Exists(recipeImage))frame.Add(CoverImage(recipeImage,pw,pw));
  else{var ph=Label("CUISINE",0,0,pw,pw,40,muted,"Semibold");ph.HorizontalAlignment=HorizontalAlignment.Center;frame.Add(ph);}
  panel.Add(frame);
  int my=pw+64;string dur=RecipeDuration(it.Minutes);
  if(dur!=""){panel.Add(Label("Temps total",40,my,pw,30,19,muted,"Medium"));panel.Add(Label(dur,40,my+30,pw,46,34,ink,"Semibold"));my+=92;}
  string serv=it.Servings>0?it.Servings+" portion"+(it.Servings>1?"s":""):it.Yield;
  if(serv!=""){panel.Add(Label("Quantité",40,my,pw,30,19,muted,"Medium"));panel.Add(Label(serv,40,my+30,pw,46,30,ink,"Semibold"));my+=92;}
  if(it.Thermo&&my<900)panel.Add(Label("Thermomix",40,my,pw,36,24,accent,"Semibold"));
  int x=pw+90,tw=1800-x-50;
  var title=Label(it.Title,x,36,tw,64,46,ink,"Semibold");panel.Add(title);
  int pages=1+recipeSteps.Count;if(!recipeLoading)recipeStep=Math.Max(0,Math.Min(pages-1,recipeStep));
  if(recipeLoading){panel.Add(Label("Chargement de la recette…",x,140,tw,50,28,muted,"Medium"));}
  else if(recipeError!=""){panel.Add(Label(recipeError,x,140,tw,50,28,muted,"Medium"));}
  else if(recipeStep==0){
   int y=118;
   if(recipeIntro!=""){
    // as many lines as the ingredients leave free (2 to 6); a longer text ends with "…" on a whole word
    int ingH=recipeIng.Sum(t=>t.StartsWith("#")?40:t.Length>70?68:40),lineH=31;
    int maxLines=y+44+ingH+2*lineH+10>896?2:Math.Clamp((896-y-44-ingH-10)/lineH,2,6);
    string txt=FitLines(recipeIntro.Replace("\r","").Replace("\n"," ").Trim(),tw,22,maxLines,out int ih);
    var intro=Label(txt,x,y,tw,ih,22,muted,"Medium");intro.MultiLine=true;intro.LineWrapMode=LineWrapMode.Word;intro.VerticalAlignment=VerticalAlignment.Top;intro.Ellipsis=false;panel.Add(intro);y+=ih+14;}
   panel.Add(Label("INGRÉDIENTS",x,y,tw,34,20,accent,"Semibold"));y+=44;
   // two columns when needed; a long line wraps on two lines; a section title never ends a column
   int bottom=896,one=40,two=68;int total=recipeIng.Sum(t=>t.StartsWith("#")?one:t.Length>42?two:one);
   int cols=y+total>bottom?2:1,cw=(tw-(cols-1)*48)/cols,col=0,cy=y,shown=0;float px=cols==2?23:26;
   for(int i=0;i<recipeIng.Count;i++){string t=recipeIng[i];bool head=t.StartsWith("#");int h=head?one:(cols==2?t.Length>42:t.Length>70)?two:one;
    if(cy+h>bottom||head&&cy+h+one>bottom&&cy>y){if(col+1>=cols){panel.Add(Label("… et "+(recipeIng.Count-shown)+" autres",x+col*(cw+48),cy,cw,one,px,muted,"Medium"));break;}col++;cy=y;}
    if(head&&cy==y&&i>0){}else if(head&&cy>y)cy+=6;
    var l=Label(head?t.TrimStart('#',' ').ToUpperInvariant():"•  "+t,x+col*(cw+48),cy,cw,h,head?17:px,head?accent:ink,head?"Semibold":"Medium");
    if(h==two){l.MultiLine=true;l.LineWrapMode=LineWrapMode.Word;l.VerticalAlignment=VerticalAlignment.Top;}
    panel.Add(l);cy+=h;shown++;}
   if(recipeIng.Count==0)panel.Add(Label("Pas d’ingrédients notés.",x,y,tw,46,27,muted,"Medium"));
  }else{
   var st=recipeSteps[recipeStep-1];
   panel.Add(Label("ÉTAPE "+recipeStep+" / "+recipeSteps.Count+(st[0]!=""?"  ·  "+st[0].ToUpperInvariant():""),x,124,tw,36,22,accent,"Semibold"));
   float px=st[1].Length>520?32:st[1].Length>320?38:44;
   int bh=st[1].Length<=180?300:st[1].Length<=320?440:680;
   var body=Label(st[1],x,182,tw,bh,px,ink,"Medium");body.MultiLine=true;body.LineWrapMode=LineWrapMode.Word;body.VerticalAlignment=VerticalAlignment.Top;body.Ellipsis=true;panel.Add(body);
   // what comes next, smaller, when there is room
   if(recipeStep<recipeSteps.Count&&bh<680){var nx=recipeSteps[recipeStep];int ny=182+bh+30;
    panel.Add(new View{Position2D=new Position2D(x,ny-16),Size2D=new Size2D(tw,2),BackgroundColor=Sf(.88f,.89f,.92f,1)});
    panel.Add(Label("ENSUITE"+(nx[0]!=""&&nx[0]!=st[0]?"  ·  "+nx[0].ToUpperInvariant():""),x,ny,tw,30,18,muted,"Semibold"));
    var nb=Label(nx[1],x,ny+38,tw,880-ny-38,26,muted,"Medium");nb.MultiLine=true;nb.LineWrapMode=LineWrapMode.Word;nb.VerticalAlignment=VerticalAlignment.Top;nb.Ellipsis=true;panel.Add(nb);}
  }
  // one mark per page: the ingredients, then each step
  if(!recipeLoading&&recipeError==""){
   int dw=Math.Min(44,Math.Max(10,(tw-40)/pages));
   for(int i=0;i<pages;i++)panel.Add(new View{Position2D=new Position2D(x+i*dw,912),Size2D=new Size2D(dw-8,10),BackgroundColor=i==recipeStep?accent:Sf(.86f,.87f,.9f,1),CornerRadius=new Vector4(5,5,5,5)});
  }
  var hint=Label(recipeStep==0&&recipeSteps.Count>0?"▶ pour la première étape · Retour : toutes les recettes":recipeStep<pages-1?"◀ ▶ étapes · Retour : toutes les recettes":"Dernière étape · ◀ revenir · Retour : toutes les recettes",x,936,tw,30,19,muted,"Medium");panel.Add(hint);
 }
 static int TextHeight(string t,int width,float px){
  try{var probe=new TextLabel{Text=t,PixelSize=px,MultiLine=true,LineWrapMode=LineWrapMode.Word,FontFamily="Quiet Inter Medium"};int h=(int)Math.Ceiling(probe.GetHeightForWidth(width));probe.Dispose();if(h>0)return h;}catch{}
  return (int)Math.Ceiling(t.Length*px*.5f/width+1)*(int)(px*1.4f);
 }
 static string FitLines(string t,int width,float px,int lines,out int height){
  int lineH=(int)Math.Ceiling(px*1.4f),max=lines*lineH+4;
  height=TextHeight(t,width,px);if(height<=max)return t;
  var words=t.Split(' ');int lo=1,hi=words.Length-1,best=1;
  while(lo<=hi){int mid=(lo+hi)/2;string c=string.Join(" ",words.Take(mid)).TrimEnd(',',';',':','.')+"…";if(TextHeight(c,width,px)<=max){best=mid;lo=mid+1;}else hi=mid-1;}
  string r=string.Join(" ",words.Take(best)).TrimEnd(',',';',':','.')+"…";height=Math.Min(max,TextHeight(r,width,px));return r;
 }
 // keys on the Recettes page; false = let the grid handle them
 bool HandleRecipesKey(string k){
  bool back=k=="XF86Back"||k=="Back"||k=="Escape"||k=="XF86Exit";
  if(recipeOpen){
   int pages=1+recipeSteps.Count;
   if(back){CloseRecipe();return true;}
   if(k=="Right"||k=="Down"||k=="Return"||k=="KP_Enter"){if(recipeStep<pages-1){recipeStep++;BuildPage();}return true;}
   if(k=="Left"||k=="Up"){if(recipeStep>0){recipeStep--;BuildPage();}return true;}
   return true;
  }
  if(area!=1||selected<0||selected>=slots.Count||slots[selected].Row<0)return false;
  int cr=slots[selected].Row,sx=slots[selected].X;
  if(k=="Down"&&Row(cr+1).Count==0&&(recipePage+1)*recPerPage<recipes.Count){recipePage++;BuildPage();area=1;selected=NearestInRow(0,sx);UpdateFocus(false);return true;}
  if(k=="Up"&&cr==0&&recipePage>0){recipePage--;BuildPage();area=1;selected=NearestInRow(recRows-1,sx);UpdateFocus(false);return true;}
  return false;
 }
}
