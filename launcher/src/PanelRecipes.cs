using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;

// Recettes tab of the panel: the recipe book as a list with photos. OK on a recipe widens the panel so it can be
// followed from the kitchen: ingredients first, then one step per page (◀ ▶), Retour back to the list.
public sealed partial class QuickLaunch {
 sealed class PanelRecipe { public RecipeSum Sum; public string Title="",Intro="",Image="",Error=""; public List<string> Ing=new List<string>(); public List<string[]> Steps=new List<string[]>(); public bool Loading=true; public int Page; }
 const int tabRecipes=4,panelSmallW=780,panelBigW=1400,prRows=8;
 List<RecipeSum> prList;readonly Dictionary<string,string> prThumbs=new Dictionary<string,string>();string prError="";bool prFetching,prResizing;
 int prSel,prFirst;PanelRecipe prView;

 int PanelIdleLimit(){return panelTab==tabBourse?120:panelTab==tabRecipes?(prView!=null?7200:180):45;}

 void BuildRecipesTab(){
  if(prView!=null){BuildRecipeBig();return;}
  if(panelHint!=null)panelHint.Text="↑/↓ choisir · OK suivre la recette en grand · Retour";
  if(prList==null){
   panelBody.Add(PL(prError!=""?prError:"Chargement du carnet…",40,140,panelW-80,40,22,pSoft));
   if(!prFetching){prFetching=true;
    Task.Run(()=>{List<RecipeSum> list=null;var thumbs=new Dictionary<string,string>();string err="";
     try{if(!CuisineReady())err="Le carnet n’est pas configuré sur la TV.";
      else using(var c=CuisineClient(12)){
       list=Recipes(c).OrderByDescending(r=>r.Fav).ThenByDescending(r=>r.Created).ToList();
       var imgs=list.Select(r=>Task.Run(()=>r.Image!=""?CacheImage(c,cuisineUrl+"/img/"+r.Image,"recipes"):"")).ToArray();Task.WaitAll(imgs,15000);
       for(int i=0;i<list.Count;i++)if(imgs[i].IsCompleted&&imgs[i].Result!="")thumbs[list[i].Id]=imgs[i].Result;}}
     catch(Exception x){err="Le carnet de recettes ne répond pas.";Tlog("panel recipes "+x.GetType().Name);}
     panelUi.Enqueue(()=>{prFetching=false;prError=err;if(list!=null){prList=list;foreach(var kv in thumbs)prThumbs[kv.Key]=kv.Value;}
      if(panelWin!=null&&panelTab==tabRecipes&&prView==null){bool onTabs=panelSel>=0&&panelSel<panelItems.Count&&panelItems[panelSel].Kind=="tab";BuildPanelTab(onTabs);ApplyPendingRecipe();}});});}
   return;}
  if(prList.Count==0){panelBody.Add(PL("Ton carnet de recettes est vide.",40,140,panelW-80,40,22,pSoft));return;}
  prSel=Math.Max(0,Math.Min(prList.Count-1,prSel));
  if(prSel<prFirst)prFirst=prSel;if(prSel>=prFirst+prRows)prFirst=prSel-prRows+1;
  prFirst=Math.Max(0,Math.Min(Math.Max(0,prList.Count-prRows),prFirst));
  int w=panelW-80;
  panelBody.Add(PL(prList.Count+" recettes · favoris d’abord",40,112,w,28,17,pSoft));
  if(prList.Count>prRows){var pos=PL((prFirst+1)+"–"+Math.Min(prList.Count,prFirst+prRows)+" / "+prList.Count,40,112,w,28,17,pFaint);pos.HorizontalAlignment=HorizontalAlignment.End;panelBody.Add(pos);}
  for(int i=prFirst;i<prList.Count&&i<prFirst+prRows;i++){var r=prList[i];int y=150+(i-prFirst)*96;
   var card=new View{Position2D=new Position2D(40,y),Size2D=new Size2D(w,88),CornerRadius=new Vector4(20,20,20,20),BackgroundColor=pTile};
   var ph=new View{Position2D=new Position2D(8,8),Size2D=new Size2D(108,72),CornerRadius=new Vector4(14,14,14,14),BackgroundColor=new Color(1,1,1,.06f),ClippingMode=ClippingModeType.ClipChildren};
   if(prThumbs.TryGetValue(r.Id,out var img))ph.Add(CoverImage(img,108,72));card.Add(ph);
   int tx=132,tw=w-tx-(r.Fav?108:20);
   var t=PL(r.Title,tx,10,tw,34,21,pWhite);t.Ellipsis=true;card.Add(t);
   string meta=string.Join(" · ",new[]{Duration(r.Minutes),r.Category,r.Thermo?"Thermomix":""}.Where(s=>s!=""));
   card.Add(PL(meta,tx,46,w-tx-20,28,17,pSoft));
   if(r.Fav){var chip=new View{Position2D=new Position2D(w-96,14),Size2D=new Size2D(80,26),CornerRadius=new Vector4(13,13,13,13),BackgroundColor=WithA(pAccent,.9f)};
    var cl=PL("FAVORI",0,0,80,26,13,new Color(.08f,.06f,.04f,1));cl.HorizontalAlignment=HorizontalAlignment.Center;chip.Add(cl);card.Add(chip);}
   panelBody.Add(card);
   panelItems.Add(new PanelItem{Kind="recipe",Id=i.ToString(),Name=r.Title,Card=card,Row=i-prFirst,Col=0});}
 }

 // test entry (quiet_panel_recipe): "" the list, "sel:<id>" the list on that recipe, "<id>[:page]" the recipe in large
 string prPending;
 void ShowPanelRecipe(string arg){
  if(arg=="close"){if(panelWin!=null)ClosePanel();return;}
  if(arg.StartsWith("tab:")){int t;int.TryParse(arg.Substring(4),out t);if(panelWin!=null&&prView!=null){prView=null;ResizePanel(false);}if(panelWin==null)OpenPanel(t);else{panelTab=t;BuildPanelTab(true);}return;}
  bool big=arg!=""&&!arg.StartsWith("sel:");
  if(panelWin!=null&&prView!=null){prView=null;ResizePanel(false);}
  if(panelWin==null)OpenPanel(tabRecipes);else if(panelTab!=tabRecipes){panelTab=tabRecipes;BuildPanelTab(true);}
  prPending=arg==""?null:arg;ApplyPendingRecipe();
 }
 void ApplyPendingRecipe(){
  if(prPending==null||prList==null||panelWin==null)return;string arg=prPending;prPending=null;
  bool sel=arg.StartsWith("sel:");var p=(sel?arg.Substring(4):arg).Split(':');int i=prList.FindIndex(r=>r.Id==p[0]);if(i<0)return;
  prSel=i;prFirst=Math.Max(0,i-2);
  if(sel){BuildPanelTab(false);SelectRecipeRow();return;}
  int page=0;if(p.Length>1)int.TryParse(p[1],out page);prStartPage=page;OpenRecipeBig(prList[i]);
 }
 int prStartPage;

 // keys of the Recettes tab; false = the panel's usual handling
 bool RecipesPanelKey(string k){
  bool ok=k=="Return"||k=="KP_Enter",back=k=="XF86Back";
  if(prView!=null){
   if(k=="XF86Exit"){ClosePanel();return true;}
   int pages=1+prView.Steps.Count;
   if(back){prView=null;ResizePanel(false);return true;}
   if(k=="Right"||k=="Down"||ok){if(!prView.Loading&&prView.Page<pages-1){prView.Page++;BuildPanelTab(false);}return true;}
   if(k=="Left"||k=="Up"){if(prView.Page>0){prView.Page--;BuildPanelTab(false);}return true;}
   return true;}
  if(panelItems.Count==0||prList==null||prList.Count==0)return false;
  var cur=panelItems[Math.Max(0,Math.Min(panelSel,panelItems.Count-1))];
  if(cur.Kind=="tab"){if(k!="Down")return false;SelectRecipeRow();return true;}
  if(cur.Kind!="recipe")return false;
  if(k=="Up"){if(prSel==0){int t=panelItems.FindIndex(x=>x.Kind=="tab"&&x.Col==panelTab);if(t>=0){panelSel=t;PaintPanel();}return true;}
   prSel--;if(prSel<prFirst){prFirst=prSel;BuildPanelTab(false);}SelectRecipeRow();return true;}
  if(k=="Down"){if(prSel<prList.Count-1){prSel++;if(prSel>=prFirst+prRows){prFirst=prSel-prRows+1;BuildPanelTab(false);}SelectRecipeRow();}return true;}
  if(k=="Left"||k=="Right")return true;
  if(ok){OpenRecipeBig(prList[prSel]);return true;}
  return false;
 }
 void SelectRecipeRow(){int j=panelItems.FindIndex(x=>x.Kind=="recipe"&&x.Id==prSel.ToString());if(j>=0){panelSel=j;PaintPanel();}}

 // the panel is a fixed-size window: it is rebuilt at the new size, on the same tab
 void ResizePanel(bool big){
  int tab=panelTab;prResizing=true;try{ClosePanel();}finally{prResizing=false;}
  panelW=big?panelBigW:panelSmallW;OpenPanel(tab);
  if(!big&&panelWin!=null)SelectRecipeRow();
 }
 void OpenRecipeBig(RecipeSum s){
  var v=new PanelRecipe{Sum=s,Title=s.Title};prThumbs.TryGetValue(s.Id,out v.Image);if(v.Image==null)v.Image="";
  prView=v;ResizePanel(true);
  Task.Run(()=>{string json=FetchRecipeJson(s.Id);
   panelUi.Enqueue(()=>{if(prView!=v)return;
    try{using(var d=JsonDocument.Parse(json)){var e=d.RootElement;v.Error=Str(e,"Error");
     if(v.Error==""){string t=Str(e,"Title");if(t!="")v.Title=t;v.Intro=Str(e,"Intro");string im=Str(e,"Image");if(im!="")v.Image=im;
      if(e.TryGetProperty("Ingredients",out var ia)&&ia.ValueKind==JsonValueKind.Array)foreach(var i in ia.EnumerateArray())v.Ing.Add(i.GetString()??"");
      if(e.TryGetProperty("Steps",out var sa)&&sa.ValueKind==JsonValueKind.Array)foreach(var st in sa.EnumerateArray())if(st.ValueKind==JsonValueKind.Array&&st.GetArrayLength()==2)v.Steps.Add(new[]{st[0].GetString()??"",st[1].GetString()??""});}}}
    catch{v.Error="Recette illisible.";}
    v.Loading=false;if(prStartPage>0){v.Page=Math.Min(prStartPage,v.Steps.Count);prStartPage=0;}Tlog("panel recipe "+s.Id+" ing="+v.Ing.Count+" steps="+v.Steps.Count+(v.Error!=""?" "+v.Error:""));
    if(panelWin!=null&&panelTab==tabRecipes)BuildPanelTab(false);});});
 }

 static int PTextHeight(string t,int width,float px,string font){
  try{var probe=new TextLabel{Text=t,PixelSize=px,MultiLine=true,LineWrapMode=LineWrapMode.Word,FontFamily=font};int h=(int)Math.Ceiling(probe.GetHeightForWidth(width));probe.Dispose();if(h>0)return h;}catch{}
  return (int)Math.Ceiling(t.Length*px*.55f/width+1)*(int)(px*1.35f);
 }
 static string PFitLines(string t,int width,float px,string font,int lines,out int height){
  int max=lines*(int)Math.Ceiling(px*1.35f)+4;
  height=PTextHeight(t,width,px,font);if(height<=max)return t;
  var words=t.Split(' ');int lo=1,hi=words.Length-1,best=1;
  while(lo<=hi){int mid=(lo+hi)/2;string c=string.Join(" ",words.Take(mid)).TrimEnd(',',';',':','.')+"…";if(PTextHeight(c,width,px,font)<=max){best=mid;lo=mid+1;}else hi=mid-1;}
  string r=string.Join(" ",words.Take(best)).TrimEnd(',',';',':','.')+"…";height=Math.Min(max,PTextHeight(r,width,px,font));return r;
 }
 TextLabel PText(string t,int x,int y,int w,int h,float px,Color c,string font){
  return new TextLabel{Text=t,Position2D=new Position2D(x,y),Size2D=new Size2D(w,h),PixelSize=px,TextColor=c,FontFamily=font,MultiLine=true,LineWrapMode=LineWrapMode.Word,VerticalAlignment=VerticalAlignment.Top,Ellipsis=false};
 }

 // the wide recipe: photo and facts on the left, the page (ingredients or one step) on the right
 void BuildRecipeBig(){
  var v=prView;var s=v.Sum;int W=panelW,H=panelH;
  const string semi="Quiet Inter Semibold",med="Quiet Inter Medium";
  int pages=1+v.Steps.Count;v.Page=Math.Max(0,Math.Min(pages-1,v.Page));
  var src=PL("Recettes",W-340,36,300,30,17,pFaint);src.HorizontalAlignment=HorizontalAlignment.End;panelBody.Add(src);
  var title=PL(v.Title,40,116,W-80,58,40,pWhite);title.Ellipsis=true;panelBody.Add(title);
  int lx=40,lw=420,top=196;
  var ph=new View{Position2D=new Position2D(lx,top),Size2D=new Size2D(lw,316),CornerRadius=new Vector4(28,28,28,28),BackgroundColor=pTile,ClippingMode=ClippingModeType.ClipChildren};
  if(v.Image!="")ph.Add(CoverImage(v.Image,lw,316));panelBody.Add(ph);
  var facts=new List<string[]>();
  if(s.Minutes>0)facts.Add(new[]{"Temps total",Duration(s.Minutes)});
  string qty=s.Servings>0?s.Servings+" portion"+(s.Servings>1?"s":""):s.Yield;if(qty!="")facts.Add(new[]{"Quantité",qty});
  if(s.Category!="")facts.Add(new[]{"Catégorie",s.Category});
  if(s.Thermo)facts.Add(new[]{"Appareil","Thermomix"});
  int fy=top+340;
  foreach(var f in facts){panelBody.Add(PL(f[0].ToUpperInvariant(),lx,fy,lw,24,15,pFaint));panelBody.Add(PL(f[1],lx,fy+24,lw,36,26,pWhite));fy+=76;}
  int x=lx+lw+50,tw=W-x-40,yMax=H-130;var accent=pAccent;
  if(v.Loading||v.Error!=""){panelBody.Add(PL(v.Loading?"Chargement de la recette…":v.Error,x,top,tw,40,24,pSoft));if(panelHint!=null)panelHint.Text="Retour : liste des recettes";return;}
  int y=top;
  if(v.Page==0){
   if(v.Intro!=""){string it=PFitLines(v.Intro.Replace("\r","").Replace("\n"," ").Trim(),tw,22,med,3,out int ih);panelBody.Add(PText(it,x,y,tw,ih+6,22,pSoft,med));y+=ih+24;}
   panelBody.Add(PL(v.Ing.Count>0?"INGRÉDIENTS":"PAS D’INGRÉDIENTS NOTÉS",x,y,tw,28,17,accent));y+=40;
   // two columns filled top to bottom; a heading never ends a column; what does not fit becomes « … et N autres »
   int cols=2,gap=36,cw=(tw-gap)/cols,col=0,cy=y,shown=0;const float ipx=24;
   var lines=v.Ing.Select(t=>t.StartsWith("#")?new{T=t.TrimStart('#',' ').ToUpperInvariant(),Head=true,Hh=40}:new{T="• "+t,Head=false,Hh=PTextHeight("• "+t,cw,ipx,semi)+6}).ToList();
   for(int i=0;i<lines.Count;i++){var l=lines[i];int need=l.Hh+(l.Head&&i+1<lines.Count?lines[i+1].Hh:0);
    bool lastCol=col==cols-1;int reserve=lastCol&&i<lines.Count-1?36:0;
    if(cy+need+reserve>yMax){if(lastCol)break;col++;cy=y;reserve=i<lines.Count-1?36:0;if(cy+need+reserve>yMax)break;}
    int cx=x+col*(cw+gap);
    if(l.Head)panelBody.Add(PL(l.T,cx,cy+8,cw,26,15,accent));
    else panelBody.Add(PText(l.T,cx,cy,cw,l.Hh,ipx,pWhite,semi));
    cy+=l.Hh;shown++;}
   int left=v.Ing.Count(t=>!t.StartsWith("#"))-lines.Take(shown).Count(l=>!l.Head);
   if(left>0)panelBody.Add(PL("… et "+left+" autre"+(left>1?"s":""),x+col*(cw+gap),Math.Min(cy,yMax-4),cw,32,22,pSoft));
  }else{
   var st=v.Steps[v.Page-1];
   panelBody.Add(PL("ÉTAPE "+v.Page+" / "+v.Steps.Count+(st[0]!=""?"  ·  "+st[0].ToUpperInvariant():""),x,y,tw,30,18,accent));y+=48;
   bool hasNext=v.Page<v.Steps.Count;int room=yMax-y-(hasNext?150:0);
   float px=38;int sh=PTextHeight(st[1],tw,px,semi);
   foreach(var p in new float[]{34,30,27,24,22}){if(sh<=room)break;px=p;sh=PTextHeight(st[1],tw,px,semi);}
   panelBody.Add(PText(st[1],x,y,tw,Math.Min(sh+8,room),px,pWhite,semi));
   if(hasNext){var nx=v.Steps[v.Page];int ny=yMax-120;
    panelBody.Add(new View{Position2D=new Position2D(x,ny-16),Size2D=new Size2D(tw,1),BackgroundColor=new Color(1,1,1,.14f)});
    panelBody.Add(PL("ENSUITE"+(nx[0]!=""&&nx[0]!=st[0]?"  ·  "+nx[0].ToUpperInvariant():""),x,ny,tw,26,15,pFaint));
    string nt=PFitLines(nx[1],tw,21,med,2,out int nh);panelBody.Add(PText(nt,x,ny+32,tw,nh+6,21,pSoft,med));}
  }
  int dw=Math.Min(44,Math.Max(10,(tw-20)/pages));
  for(int i=0;i<pages;i++)panelBody.Add(new View{Position2D=new Position2D(x+i*dw,H-96),Size2D=new Size2D(dw-8,10),BackgroundColor=i==v.Page?accent:new Color(1,1,1,.18f),CornerRadius=new Vector4(5,5,5,5)});
  if(panelHint!=null)panelHint.Text=v.Page==0&&v.Steps.Count>0?"▶ première étape · Retour : liste des recettes":v.Page<pages-1?"◀ ▶ étapes · Retour : liste des recettes":"Dernière étape · ◀ revenir · Retour : liste des recettes";
 }
}
