using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;

// The home recipe book (the site in config/cuisine.txt: url=…, key=… read-only key sent as X-TV-Key).
// "la recette du chili", "qu'est-ce qu'on mange ce soir", "un dessert rapide", "mes recettes au thermomix":
// a strip of photos picked with ◀ ▶, OK shows the recipe (ingredients, then one step at a time).
public sealed partial class QuickLaunch {
 sealed class RecipeSum { public string Id="",Title="",Category="",Image="",Text="",TitleF="",Yield=""; public bool Fav,Thermo; public int Minutes,Servings; public long Created; }
 static readonly Regex askRecipe=new Regex(@"\brecettes?\b|\bcuisiner\b|\bingr[ée]dients?\b|qu.est.ce qu.(?:on|je|j)\W*(?:mange|pr[ée]pare|cuisine|fai[st] (?:[àa] manger|ce soir|pour (?:le )?d[îi]ner))|\bid[ée]es? (?:de |pour (?:le |un |une )?)?(?:repas|d[îi]ner|d[ée]jeuner|plat|dessert|g[âa]teau)|\b(?:on mange|je mange|manger) quoi\b|\bthermomix\b|\bairfryer\b",I);
 static readonly Regex askHowCook=new Regex(@"\bcomment (?:on )?(?:fait|faire|fais|pr[ée]par\w*|cuisin\w*|r[ée]alis\w*)\b",I);
 static readonly HashSet<string> recipeStop=new HashSet<string>(("recette recettes mes ma mon ta ton tes les le la de du des d l un une au aux a avec et pour quoi qu que qui est ce cette on je j tu te me m moi nous vous "+
  "faire fait fais cuisine cuisiner preparer prepare prepares montre montrer affiche afficher trouve trouver retrouve retrouver cherche chercher donne donner propose proposer idee idees soir midi "+
  "repas diner dejeuner manger mange il y as ai a en dans carnet site belair veux voudrais aimerais peux peut comment ingredient ingredients besoin faut quel quelle quels quelles liste "+
  "toutes tous tout toute autre autres chose truc bon bonne bien simple sur s n ne pas plus moins maintenant aujourd hui demain envie fais realiser cuire cuisines ouvre ouvrir lance lancer").Split(' '));
 static string cuisineUrl,cuisineKey;static DateTime cuisineLoaded=DateTime.MinValue;
 static List<RecipeSum> recipeList;static DateTime recipeListAt=DateTime.MinValue;
 static readonly object recipeLock=new object();
 static bool CuisineReady(){
  if((DateTime.UtcNow-cuisineLoaded).TotalMinutes<10)return cuisineUrl!=null&&cuisineKey!=null;
  cuisineLoaded=DateTime.UtcNow;cuisineUrl=null;cuisineKey=null;
  try{string f=System.IO.Path.Combine(SharedDir("config"),"cuisine.txt");if(!File.Exists(f))return false;
   foreach(var line in File.ReadAllLines(f)){var kv=line.Split(new[]{'='},2);if(kv.Length<2)continue;
    if(kv[0].Trim()=="url")cuisineUrl=kv[1].Trim().TrimEnd('/');else if(kv[0].Trim()=="key")cuisineKey=kv[1].Trim();}
  }catch(Exception x){Tlog("cuisine config "+x.GetType().Name);}
  return cuisineUrl!=null&&cuisineKey!=null;
 }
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
 static HttpClient CuisineClient(int seconds){var c=WebClient(seconds);c.DefaultRequestHeaders.Add("X-TV-Key",cuisineKey);return c;}
 static List<RecipeSum> Recipes(HttpClient c){
  lock(recipeLock){
   if(recipeList!=null&&(DateTime.UtcNow-recipeListAt).TotalMinutes<5)return recipeList;
   var list=new List<RecipeSum>();
   using(var d=JsonDocument.Parse(c.GetStringAsync(cuisineUrl+"/api/recipes").GetAwaiter().GetResult()))
    foreach(var r in d.RootElement.EnumerateArray()){
     var s=new RecipeSum{Id=Str(r,"id"),Title=Str(r,"title"),Category=Str(r,"category"),Image=Str(r,"image"),Yield=Str(r,"yieldText")};
     s.Text=Fold(Str(r,"text"));s.TitleF=Fold(s.Title);
     s.Fav=r.TryGetProperty("favorite",out var fv)&&fv.ValueKind==JsonValueKind.True;s.Thermo=r.TryGetProperty("thermomix",out var tv)&&tv.ValueKind==JsonValueKind.True;
     if(r.TryGetProperty("minutes",out var mi)&&mi.ValueKind==JsonValueKind.Number)s.Minutes=mi.GetInt32();
     if(r.TryGetProperty("servings",out var sv)&&sv.ValueKind==JsonValueKind.Number)s.Servings=(int)sv.GetDouble();
     if(r.TryGetProperty("created",out var cr)&&cr.ValueKind==JsonValueKind.Number)s.Created=cr.GetInt64();
     if(s.Id!="")list.Add(s);}
   recipeList=list;recipeListAt=DateTime.UtcNow;return list;
  }
 }
 static string Stem(string w){return w.Length>3&&(w.EndsWith("s")||w.EndsWith("x"))?w.Substring(0,w.Length-1):w;}
 static bool HasWord(string text,string stem){return Regex.IsMatch(text,@"(?:^|\s)"+Regex.Escape(stem));}
 // the recipes that fit the question, best first; generic = nothing asked in particular ("qu'est-ce qu'on mange")
 static List<Tuple<RecipeSum,int>> FindRecipes(List<RecipeSum> all,string q,out bool generic,out int wordCount,out string what){
  string f=Fold(q);what="";
  string cat=Regex.IsMatch(f,@"\b(dessert|gateau|gateaux|sucre|sucree)s?\b")?"Dessert":Regex.IsMatch(f,@"\bsauces?\b")?"Sauce":Regex.IsMatch(f,@"\b(pain|pains|boulangerie|viennoiseries?)\b")?"Boulangerie":
   Regex.IsMatch(f,@"\b(accompagnements?|garnitures?)\b")?"Accompagnement":Regex.IsMatch(f,@"\b(conserves?|bocaux|bocal)\b")?"Conserves":Regex.IsMatch(f,@"\b(plats?|plat principal)\b")?"Plat":"";
  bool thermo=Regex.IsMatch(f,@"\bthermomix\b"),air=Regex.IsMatch(f,@"\bair ?fryer\b"),quick=Regex.IsMatch(f,@"\b(rapides?|vite|presses?|en vitesse)\b"),fav=Regex.IsMatch(f,@"\bfavori(te)?s?\b"),
   veg=Regex.IsMatch(f,@"\b(vegetarien(ne)?s?|vege|sans viande)\b");
  var words=f.Split(' ',StringSplitOptions.RemoveEmptyEntries).Where(w=>w.Length>1&&!recipeStop.Contains(w)&&!Regex.IsMatch(w,@"^(dessert|gateau|gateaux|sucre|sucree|sauces?|pains?|boulangerie|accompagnements?|garnitures?|conserves?|bocaux|bocal|plats?|principal|thermomix|airfryer|air|fryer|rapides?|vite|presses?|vitesse|favori|favoris|favorite|favorites|vegetarien|vegetarienne|vegetariens|vege|sans|viande|soir|ce)$")).Select(Stem).Distinct().ToList();
  wordCount=words.Count;generic=words.Count==0;
  if(cat!="")what=cat=="Plat"?"plats":cat=="Conserves"?"conserves":cat.ToLowerInvariant()+"s";
  var extra=new List<string>();if(quick)extra.Add("rapides");if(veg)extra.Add("végétariennes");if(thermo)extra.Add("au Thermomix");if(air)extra.Add("à l’airfryer");if(fav)extra.Add("en favori");
  if(extra.Count>0)what=(what!=""?what+" ":"")+string.Join(" ",extra);
  if(words.Count>0)what=(what!=""?what+" ":"")+"« "+string.Join(" ",words)+" »";
  var res=new List<Tuple<RecipeSum,int>>();
  foreach(var r in all){
   if(cat!=""&&r.Category!=cat)continue;
   if(thermo&&!r.Thermo&&!r.Text.Contains("thermomix"))continue;
   if(air&&!r.Text.Contains("airfryer")&&!r.Text.Contains("air fryer"))continue;
   if(quick&&(r.Minutes<=0||r.Minutes>35))continue;
   if(fav&&!r.Fav)continue;
   if(veg&&Regex.IsMatch(r.Text,@"\b(poulet|dinde|boeuf|porc|lardons?|jambon|viande|veau|agneau|saucisses?|chorizo|bacon)\b"))continue;
   int score=0,hit=0;
   foreach(var w in words){int s=HasWord(r.TitleF,w)?3:HasWord(r.Text,w)?1:0;if(s>0)hit++;score+=s;}
   if(words.Count>0&&hit<Math.Max(1,(words.Count+1)/2))continue;
   res.Add(Tuple.Create(r,score));}
  if(generic&&cat==""&&!thermo&&!air&&!quick&&!fav&&!veg){
   // nothing in particular: dishes, in an order that changes every day
   var day=new Random(DateTime.Now.DayOfYear*31+DateTime.Now.Year);
   return res.Where(t=>t.Item1.Category=="Plat").OrderBy(_=>day.Next()).Take(8).ToList();}
  return res.OrderByDescending(t=>t.Item2).ThenByDescending(t=>t.Item1.Fav).ThenByDescending(t=>t.Item1.Created).Take(10).ToList();
 }
 // for "comment on fait …": only when the book has it, else the question goes to the chat
 static bool RecipeHit(string q){
  try{if(!CuisineReady())return false;
   using(var c=CuisineClient(5)){var all=Recipes(c);var r=FindRecipes(all,q,out bool generic,out int n,out _);return !generic&&r.Count>0&&r[0].Item2>=3*n;}
  }catch{return false;}
 }
 static string Duration(int min){return min<=0?"":min<60?min+" min":min/60+" h"+(min%60>0?" "+(min%60).ToString("00"):"");}
 static string ToolRecipes(string q){
  if(!CuisineReady())return null;
  assistBy="recettes";
  using(var c=CuisineClient(8)){
   List<RecipeSum> all;
   try{all=Recipes(c);}catch(Exception x){Tlog("cuisine list "+x.GetType().Name+" "+x.Message);return "Le carnet de recettes ne répond pas pour le moment.";}
   var found=FindRecipes(all,q,out bool generic,out int nWords,out string what);
   if(found.Count==0)return what!=""?"Pas de recette "+what+" dans ton carnet.":"Ton carnet de recettes est vide.";
   // the whole recipe and its photo, for each one shown
   var full=found.Select(t=>Task.Run(()=>{
    var r=t.Item1;var card=new FilmCard{Title=r.Title,Genre=string.Join(" · ",new[]{Duration(r.Minutes),r.Category}.Where(s=>s!="")),
     Where=string.Join(" · ",new[]{r.Servings>0?r.Servings+" portion"+(r.Servings>1?"s":""):r.Yield,r.Thermo?"Thermomix":""}.Where(s=>s!="")),Kind="recette",
     Ingredients=new List<string>(),Steps=new List<string>()};
    try{using(var d=JsonDocument.Parse(c.GetStringAsync(cuisineUrl+"/api/recipes/"+Uri.EscapeDataString(r.Id)).GetAwaiter().GetResult())){var e=d.RootElement;
     if(e.TryGetProperty("ingredients",out var ing)&&ing.ValueKind==JsonValueKind.Array)foreach(var i in ing.EnumerateArray())if(i.ValueKind==JsonValueKind.String&&i.GetString().Trim()!="")card.Ingredients.Add(i.GetString().Trim());
     string section="";
     if(e.TryGetProperty("steps",out var st)&&st.ValueKind==JsonValueKind.Array)foreach(var s in st.EnumerateArray()){
      if(s.ValueKind!=JsonValueKind.String)continue;string line=s.GetString().Trim();if(line=="")continue;
      if(line.StartsWith("#")){section=line.TrimStart('#',' ');continue;}
      card.Steps.Add(section+"\u0001"+line);}
     card.Desc=Str(e,"intro");
    }}catch(Exception x){Tlog("cuisine recipe "+r.Id+" "+x.GetType().Name);}
    if(r.Image!="")card.Poster=CacheImage(c,cuisineUrl+"/img/"+r.Image,"recipes");
    return card;})).ToArray();
   Task.WaitAll(full,10000);
   var cards=new List<FilmCard>();
   for(int i=0;i<full.Length;i++)cards.Add(full[i].IsCompleted?full[i].Result:new FilmCard{Title=found[i].Item1.Title,Kind="recette",Ingredients=new List<string>(),Steps=new List<string>()});
   // one recipe clearly asked for: it opens directly (the others stay on the strip behind it)
   bool direct=!generic&&nWords>0&&found[0].Item2>=3*nWords&&(found.Count==1||found[1].Item2<found[0].Item2);
   assistModule=new AssistModule{Kind="screen",Films=cards,Recipes=true,Step=direct?0:-1};
   Tlog("cuisine "+found.Count+" found, direct="+direct+" photos="+cards.Count(x=>x.Poster!=""));
   if(direct){var f=cards[0];var r=found[0].Item1;
    string meta=string.Join(", ",new[]{Duration(r.Minutes),f.Where}.Where(s=>s!=""));
    return f.Title+(meta!=""?" : "+meta:"")+". "+f.Ingredients.Count(x=>!x.StartsWith("#"))+" ingrédients, "+f.Steps.Count+" étape"+(f.Steps.Count>1?"s":"")+"."+
     (found.Count>1?" Aussi dans ton carnet : "+string.Join(", ",found.Skip(1).Take(2).Select(t=>t.Item1.Title))+".":"");}
   string intro=generic&&what==""?"Des idées de ton carnet : ":found.Count==1?"Une recette"+(what!=""?" "+what:"")+" : ":found.Count+" recettes"+(what!=""?" "+what:"")+" : ";
   return intro+string.Join(" ; ",cards.Take(5).Select(x=>x.Title))+(cards.Count>5?" ; et "+(cards.Count-5)+" autres sur la carte":"")+".";
  }
 }

 // ---- for the Recettes page of Home: the whole book (photos cached here), then one recipe at a time ----
 static string FetchRecipesJson(bool fresh){
  if(!CuisineReady())return JsonSerializer.Serialize(new{Error="Le carnet n’est pas configuré sur la TV."});
  try{using(var c=CuisineClient(12)){
   if(fresh)lock(recipeLock)recipeList=null;
   var all=Recipes(c);
   var imgs=all.Select(r=>Task.Run(()=>r.Image!=""?CacheImage(c,cuisineUrl+"/img/"+r.Image,"recipes"):"")).ToArray();Task.WaitAll(imgs,20000);
   var items=all.Select((r,i)=>new{r.Id,r.Title,r.Category,r.Minutes,r.Servings,r.Yield,r.Thermo,r.Fav,r.Created,Image=imgs[i].IsCompleted?imgs[i].Result:""})
    .OrderByDescending(x=>x.Fav).ThenByDescending(x=>x.Created).ToList();
   Tlog("cuisine page "+items.Count+" photos="+items.Count(x=>x.Image!=""));
   return JsonSerializer.Serialize(new{Items=items});
  }}catch(Exception x){Tlog("cuisine page "+x.GetType().Name+" "+x.Message);return JsonSerializer.Serialize(new{Error="Le carnet de recettes ne répond pas."});}
 }
 static string FetchRecipeJson(string id){
  if(!CuisineReady())return JsonSerializer.Serialize(new{Id=id,Error="Le carnet n’est pas configuré sur la TV."});
  try{using(var c=CuisineClient(10))using(var d=JsonDocument.Parse(c.GetStringAsync(cuisineUrl+"/api/recipes/"+Uri.EscapeDataString(id)).GetAwaiter().GetResult())){
   var e=d.RootElement;var ing=new List<string>();var steps=new List<string[]>();string section="";
   if(e.TryGetProperty("ingredients",out var ia)&&ia.ValueKind==JsonValueKind.Array)foreach(var i in ia.EnumerateArray())if(i.ValueKind==JsonValueKind.String&&i.GetString().Trim()!="")ing.Add(i.GetString().Trim());
   if(e.TryGetProperty("steps",out var sa)&&sa.ValueKind==JsonValueKind.Array)foreach(var s in sa.EnumerateArray()){
    if(s.ValueKind!=JsonValueKind.String)continue;string line=s.GetString().Trim();if(line=="")continue;
    if(line.StartsWith("#")){section=line.TrimStart('#',' ');continue;}
    steps.Add(new[]{section,line});}
   string img=Str(e,"image");string local=img!=""?CacheImage(c,cuisineUrl+"/img/"+img,"recipes"):"";
   return JsonSerializer.Serialize(new{Id=id,Title=Str(e,"title"),Intro=Str(e,"intro"),Notes=Str(e,"notes"),Image=local,Ingredients=ing,Steps=steps});
  }}catch(Exception x){Tlog("cuisine recipe "+id+" "+x.GetType().Name);return JsonSerializer.Serialize(new{Id=id,Error="Recette introuvable pour le moment."});}
 }
 static int ReplyRecipes(string key,string json){
  IntPtr c;int r=app_control_create(out c);if(r!=0)return r;
  try{
   r=app_control_set_app_id(c,"com.samsung.tv.bixby-promotion");
   if(r==0)r=app_control_set_operation(c,"http://tizen.org/appcontrol/operation/default");
   if(r==0)r=app_control_add_extra_data(c,"quiet_page","extra");
   if(r==0)r=app_control_add_extra_data(c,key,json);
   if(r==0)r=app_control_send_launch_request(c,IntPtr.Zero,IntPtr.Zero);
   return r;
  }finally{app_control_destroy(c);}
 }

 // ---- the recipe on the card: page 0 the ingredients, then one step per page ----
 void DrawRecipe(){
  var m=screenMod;if(m==null||screenBox==null)return;
  if(screenMenu!=null){screenBox.Remove(screenMenu);screenMenu.Dispose();}
  var f=m.Films[m.Sel];int w=screenBox.Size2D.Width,h=screenBox.Size2D.Height,pages=1+f.Steps.Count;
  m.MenuSel=Math.Max(0,Math.Min(pages-1,m.MenuSel));int p=m.MenuSel;
  var dim=new Color(1,1,1,.6f);var gold=new Color("#F5C518");
  screenMenu=new View{Size2D=new Size2D(w,h),BackgroundColor=new Color(.07f,.09f,.14f,.98f),CornerRadius=new Vector4(16,16,16,16)};
  int pw=280;
  var frame=new View{Position2D=new Position2D(8,8),Size2D=new Size2D(pw,pw),BackgroundColor=new Color(1,1,1,.06f),CornerRadius=new Vector4(14,14,14,14),ClippingMode=ClippingModeType.ClipChildren};
  if(f.Poster!="")frame.Add(CoverImage(f.Poster,pw,pw));
  else frame.Add(Lbl("🍽",0,0,pw,pw,80,dim,HorizontalAlignment.Center));
  screenMenu.Add(frame);
  if(f.Genre!="")screenMenu.Add(Lbl(f.Genre,8,pw+18,pw,26,18,gold,HorizontalAlignment.Begin));
  if(f.Where!="")screenMenu.Add(Lbl(f.Where,8,pw+46,pw,26,17,dim,HorizontalAlignment.Begin));
  screenMenu.Add(Lbl(p==0?"◀ ▶ étapes · Retour : liste":"Page "+(p+1)+" / "+pages+" · Retour : liste",8,h-30,pw,24,14,new Color(1,1,1,.45f),HorizontalAlignment.Begin));
  int x=pw+32,tw=w-x-12;
  screenMenu.Add(Lbl(f.Title,x,4,tw,40,26,Color.White,HorizontalAlignment.Begin));
  if(p==0){
   screenMenu.Add(Lbl(f.Ingredients.Count>0?"Ingrédients":"Pas d’ingrédients notés",x,48,tw,26,17,gold,HorizontalAlignment.Begin));
   int lh=29,rows=Math.Max(1,(h-84)/lh),cols=f.Ingredients.Count>rows?2:1,cw=(tw-(cols-1)*20)/cols;
   for(int i=0;i<f.Ingredients.Count&&i<rows*cols;i++){string t=f.Ingredients[i];bool head=t.StartsWith("#");
    if(i==rows*cols-1&&f.Ingredients.Count>rows*cols)t="… et "+(f.Ingredients.Count-i)+" autres";
    screenMenu.Add(Lbl(head?t.TrimStart('#',' '):"• "+t,x+(i/rows)*(cw+20),80+(i%rows)*lh,cw,lh,head?16:19,head?gold:Color.White,HorizontalAlignment.Begin));}
   if(f.Steps.Count>0)screenMenu.Add(Lbl("▶ étape 1",w-150,h-34,140,28,17,new Color("#7C5CFF"),HorizontalAlignment.End));
  }else{
   var part=f.Steps[p-1].Split('\u0001');string section=part[0],text=part.Length>1?part[1]:part[0];
   screenMenu.Add(Lbl("Étape "+p+" / "+f.Steps.Count+(section!=""?"  ·  "+section:""),x,48,tw,28,18,gold,HorizontalAlignment.Begin));
   float px=text.Length>420?22:text.Length>260?25:29;
   screenMenu.Add(new TextLabel{Text=text,Position2D=new Position2D(x,86),Size2D=new Size2D(tw,h-130),PixelSize=px,TextColor=Color.White,MultiLine=true,LineWrapMode=LineWrapMode.Word,VerticalAlignment=VerticalAlignment.Top,Ellipsis=true});
   // where we are: one dot per step
   int n=f.Steps.Count,dw=Math.Min(18,Math.Max(6,(tw-20)/Math.Max(1,n)));
   for(int i=0;i<n;i++)screenMenu.Add(new View{Position2D=new Position2D(x+i*dw,h-24),Size2D=new Size2D(dw-6,8),BackgroundColor=i==p-1?new Color("#7C5CFF"):new Color(1,1,1,.18f),CornerRadius=new Vector4(4,4,4,4)});
  }
  screenBox.Add(screenMenu);
  try{if(assistSrc!=null)assistSrc.Text=ScreenHint(m);}catch{}
 }
 // keys while a recipe is open; false = not handled here
 bool RecipeKey(AssistModule m,string k,bool ok,bool back){
  if(m.MenuSel<0)return false;
  var f=m.Films[m.Sel];int pages=1+f.Steps.Count;
  if(back){CloseScreenMenu();m.Step=-1;try{if(assistSrc!=null)assistSrc.Text=ScreenHint(m);}catch{}return true;}
  if(k=="Right"||k=="Down"||ok){if(m.MenuSel<pages-1){m.MenuSel++;DrawRecipe();}return true;}
  if(k=="Left"||k=="Up"){if(m.MenuSel>0){m.MenuSel--;DrawRecipe();}return true;}
  return true;
 }
 static string ScreenHint(AssistModule m){return m!=null&&m.Recipes&&m.MenuSel>=0?"◀ ▶ étapes · Retour : liste des recettes":m!=null&&m.Recipes?"◀ ▶ parcourir · OK voir la recette · ▲ Fermer · Retour réduire":"◀ ▶ parcourir · OK ouvrir · ▲ Fermer · Retour réduire";}
}
