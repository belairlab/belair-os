using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Tizen.NUI;
using Tizen.NUI.BaseComponents;

// The assistant's second set of tools: conversation memory and notes, timers, TV volume and inputs, search inside
// Apple TV apps, home questions answered from Home Assistant, TV listings, news, football, Wikipedia, the calendar,
// and the web search that feeds the general chat.
public sealed partial class QuickLaunch {
 sealed class RowItem { public string Badge="",BadgeColor="",BadgeText="",Title="",Sub="",Right="",Image=""; }
sealed class RouteMap { public List<Tuple<string,int,int>> Tiles=new List<Tuple<string,int,int>>(),Labels=new List<Tuple<string,int,int>>(); public string Svg="",Summary="",Times=""; }
 const RegexOptions I=RegexOptions.IgnoreCase;
 const string tvEntity="media_player.salon_tv_2";

 // ---------------- conversation memory ----------------
 // Every question and its answer, whatever answered it, for 15 minutes: the chat sees them, and they can be repeated,
 // asked again or listed.
 static readonly List<string[]> convo=new List<string[]>();static DateTime convoAt=DateTime.MinValue;static readonly object convoLock=new object();
 static void Remember(string q,string a){
  if(string.IsNullOrWhiteSpace(q)||string.IsNullOrWhiteSpace(a))return;
  lock(convoLock){if((DateTime.UtcNow-convoAt).TotalMinutes>15)convo.Clear();convo.Add(new[]{q,a,DateTime.Now.ToString("HH:mm")});while(convo.Count>12)convo.RemoveAt(0);convoAt=DateTime.UtcNow;}
 }
 static List<string[]> Recent(){lock(convoLock){if((DateTime.UtcNow-convoAt).TotalMinutes>15)convo.Clear();return convo.ToList();}}
 static readonly Regex askHistory=new Regex(@"qu.est.ce que je (t.ai|vous ai) (demand|dit)|mes (derni[èe]res |pr[ée]c[ée]dentes )?questions|l.historique|on a parl[ée] de quoi",I);
 static readonly Regex askRepeat=new Regex(@"^\W*(r[ée]p[eè]te|redis[- ]le|redis[- ]moi|tu peux r[ée]p[ée]ter|je n.ai pas (eu le temps de )?(lu|vu|compris))",I);
 static readonly Regex askRerun=new Regex(@"\b(relance|refais|repose|redemande|recommence|actualise|mets? [àa] jour)\b.{0,30}\b(question|demande|recherche|pr[ée]c[ée]dente|derni[èe]re|d.avant|[çc]a|premi[èe]re|deuxi[èe]me|troisi[èe]me|[1-9])\b|^\W*(relance|refais|recommence|actualise)\W*$",I);
 static string MemoryCommand(string q,out string rerun){
  rerun=null;var h=Recent();
  if(askRerun.IsMatch(q)){
   if(h.Count==0)return "Je n’ai pas de question récente à relancer.";
   // numbered as in the list ("la deuxième" = the second most recent); "d'avant" = the one before the last
   int n=Regex.IsMatch(q,@"\b(premi[èe]re|1)\b",I)?1:Regex.IsMatch(q,@"\b(deuxi[èe]me|2|avant[- ]derni[èe]re|d.avant|pr[ée]c[ée]dente)\b",I)?2:Regex.IsMatch(q,@"\b(troisi[èe]me|3)\b",I)?3:Regex.IsMatch(q,@"\b(quatri[èe]me|4)\b",I)?4:1;
   n=Math.Min(n,h.Count);rerun=h[h.Count-n][0];return null;
  }
  if(askRepeat.IsMatch(q)&&h.Count>0){assistBy="mémoire";return h[h.Count-1][1];}
  if(askHistory.IsMatch(q)){
   assistBy="mémoire";if(h.Count==0)return "Tu ne m’as rien demandé ces 15 dernières minutes.";
   var rows=h.AsEnumerable().Reverse().Take(6).Select((x,i)=>new RowItem{Badge=(i+1).ToString(),BadgeColor="7C5CFF",Title=x[0],Sub=x[1].Length>90?x[1].Substring(0,90)+"…":x[1],Right=x[2]}).ToList();
   assistModule=new AssistModule{Kind="rows",Rows=rows};
   return "Tes dernières questions. Dis « relance la deuxième » pour en reposer une.";
  }
  return null;
 }

 // ---------------- personal notes ----------------
 // "Souviens-toi que…" is kept on the TV (shared folder) and given to the chat with every question.
 static string NotesPath(){return System.IO.Path.Combine(SharedDir("assistant"),"notes.txt");}
 static List<string> LoadNotes(){try{return File.Exists(NotesPath())?File.ReadAllLines(NotesPath()).Where(l=>l.Trim()!="").ToList():new List<string>();}catch{return new List<string>();}}
 static string NotesCommand(string q){
  var m=Regex.Match(q,@"^\W*(?:souviens[- ]toi|rappelle[- ]toi|retiens|m[ée]morise|note|n.oublie pas)\s+(?:bien\s+)?(?:que\s+|qu.|de\s+|d.)?(.{3,})$",I);
  if(m.Success){
   string fact=m.Groups[1].Value.Trim().TrimEnd('.','!');var n=LoadNotes();n.Add(DateTime.Now.ToString("yyyy-MM-dd")+" | "+fact);while(n.Count>80)n.RemoveAt(0);
   try{File.WriteAllLines(NotesPath(),n);}catch(Exception x){Tlog("assist notes "+x.GetType().Name);return "Je n’ai pas réussi à l’enregistrer.";}
   assistBy="mémoire";return "C’est noté : "+fact+".";
  }
  m=Regex.Match(q,@"^\W*(?:oublie|efface|supprime)\s+(?:la note\s+|ce que je t.ai dit\s+)?(?:que\s+|qu.|sur\s+|[àa] propos d[eu]?\s+|la note sur\s+)?(.{3,})$",I);
  if(m.Success&&!Regex.IsMatch(q,@"minuteur|timer|alarme|rappel\b|mise en veille",I)){
   var words=Regex.Matches(m.Groups[1].Value.ToLowerInvariant(),@"[\p{L}\d]{4,}").Select(x=>x.Value).Where(w=>w!="note"&&w!="notes").ToList();
   var n=LoadNotes();int before=n.Count;if(words.Count>0)n=n.Where(l=>!words.Any(w=>l.ToLowerInvariant().Contains(w))).ToList();
   if(n.Count==before)return "Je n’avais rien noté à ce sujet.";
   try{File.WriteAllLines(NotesPath(),n);}catch{}assistBy="mémoire";return "C’est oublié ("+(before-n.Count)+" note"+(before-n.Count>1?"s":"")+").";
  }
  if(Regex.IsMatch(q,@"qu.est.ce que tu (sais|as retenu|as not[ée])|tes notes|mes notes|ce que tu sais (sur|de) moi",I)){
   var n=LoadNotes();assistBy="mémoire";if(n.Count==0)return "Je n’ai encore rien noté. Dis « souviens-toi que… ».";
   assistModule=new AssistModule{Kind="rows",Rows=n.AsEnumerable().Reverse().Take(6).Select(l=>{var p=l.Split(" | ",2);return new RowItem{Title=p.Length>1?p[1]:l,Right=p.Length>1?DateTime.TryParse(p[0],out var d)?d.ToString("d MMM",fr):"":""};}).ToList()};
   return n.Count+" note"+(n.Count>1?"s":"")+" enregistrée"+(n.Count>1?"s":"")+".";
  }
  return null;
 }
 static string NotesForPrompt(){var n=LoadNotes();return n.Count==0?null:"Notes personnelles que l’utilisateur t’a demandé de retenir (sers-t’en si la question s’y rapporte) :\n"+string.Join("\n",n.Select(l=>"- "+l.Split(" | ",2).Last()));}

 // ---------------- request log ----------------
 // One JSON line per request, kept on the TV for the weekly review of what failed or was slow.
 static void LogRequest(string heard,string route,long ms,string answer){
  try{
   string p=System.IO.Path.Combine(SharedDir("assistant"),"history.jsonl");
   var fi=new FileInfo(p);if(fi.Exists&&fi.Length>400000){var lines=File.ReadAllLines(p);File.WriteAllLines(p,lines.Skip(lines.Length/2));}
   File.AppendAllText(p,JsonSerializer.Serialize(new{t=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),q=heard,r=route,ms,mic=assistMic,stt=assistSttBy,a=answer!=null&&answer.Length>200?answer.Substring(0,200):answer})+"\n");
  }catch{}
 }

 // ---------------- transcripts that are not speech ----------------
 static bool Gibberish(string t){
  if(Regex.IsMatch(t,@"[\p{IsCyrillic}\p{IsGreek}\p{IsArabic}\p{IsHebrew}\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}\p{IsThai}]"))return true;
  if(Regex.Matches(t,@"\p{L}").Count<3)return true;
  return Regex.IsMatch(t,@"sous-titr|amara\.org|merci d.avoir regard|abonnez-vous|n.oubliez pas de (vous abonner|liker)",I);
 }

 // ---------------- follow-ups ----------------
 // "Et demain ?", "et à Lyon ?", "et le RER A ?", "et Apple ?": the last tool again, with what changed.
 static string lastTool="",lastToolQ="",lastStation="";static DateTime lastToolAt=DateTime.MinValue;
 static readonly Regex followUp=new Regex(@"^\W*(et|mais|plut[ôo]t|sinon|pareil|m[êe]me chose)\b",I);
 static readonly Regex periodRx=new Regex(@"apr[eè]s[- ]demain|\bdemain\b|aujourd.hui|ce soir|cette nuit|(ce )?week[- ]?end|(cette )?semaine|\b(lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche)\b",I);
 static string PeriodWords(string q){var m=periodRx.Match(q);return m.Success?m.Value:"";}
 static string PlaceIn(string q){
  string place="";
  for(var mm=Regex.Match(q,@"\b(?:[àa]|au|aux|en|sur|pour|de|du|vers)\s+((?:[A-ZÀ-Ý][\wÀ-ÿ'’-]*)(?:[ -](?:[A-ZÀ-Ý][\wÀ-ÿ'’-]*|sur|en|de|la|le|les))*)");mm.Success;mm=mm.NextMatch()){
   string c=mm.Groups[1].Value.Trim();if(!Regex.IsMatch(c,@"^(Paris|Bel[- ]Air|Ici|Demain|Aujourd)",I))place=c;}
  return place;
 }
 static string LineSpec(string q){var m=Regex.Match(q,@"\b(m[ée]tro|rer|bus|tram|ligne)\s*([0-9]{1,3}[ab]?\b|[a-e]\b|t\s?[0-9]{1,2}[ab]?\b)?",I);return m.Success?m.Value.Trim():"métro";}
 static string FollowUpQuery(string q,out string tool){
  tool=null;
  if(lastTool==""||(DateTime.UtcNow-lastToolAt).TotalMinutes>5)return null;
  int words=q.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length;
  if(!followUp.IsMatch(q)&&words>4)return null;
  string rest=Regex.Replace(q,@"^\W*(et|mais|plut[ôo]t|sinon|pareil|m[êe]me chose)\b[\s,]*((pour|[àa]|au|aux|en|sur|de|du|avec|dans)\s+)?","",I).Trim(' ','?','.','!',',');
  if(rest==""||rest.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>5)return null;
  // a new question ("et pourquoi…", "et comment…") is not a follow-up on a tool
  if(Regex.IsMatch(rest,@"\b(pourquoi|comment|qui|quoi|que|qu.est|explique|raconte|c.est quoi)\b",I))return null;
  string last=lastToolQ;tool=lastTool;
  switch(lastTool){
   case "weather":{
    string per=PeriodWords(q),place=PlaceIn(q);
    if(place==""&&per==""&&Regex.IsMatch(rest,@"^[A-ZÀ-Ý]"))place=rest;
    if(per==""&&place=="")return null;
    string lp=PeriodWords(last),lpl=PlaceIn(last);string pl=place!=""?place:lpl;
    return "météo "+(per!=""?per:lp)+(pl!=""?" à "+pl:"");}
   case "transit":{
    var lm=Regex.Match(rest,@"^(le |la )?(m[ée]tro|rer|bus|tram|ligne)\b",I);
    if(lm.Success)return "prochain "+LineSpec(rest)+" à "+(lastStation!=""?lastStation:"Bel-Air");
    return "prochain "+LineSpec(last)+" à "+rest;}
   case "markets":return "cours de "+rest;
   case "recettes":return "recette "+rest;
   case "sports":return "match de "+rest;
   case "home":return (Regex.IsMatch(last,@"humidit",I)?"quelle humidité dans ":"quelle température dans ")+rest;
   case "guide":return "programme télé "+rest;
   case "agenda":return "agenda "+rest;
  }
  tool=null;return null;
 }

 // ---------------- timers and sleep timer ----------------
 sealed class AssistTimer{public string Label="";public DateTime End;public int Seconds;public bool Sleep,Warned;}
 static readonly List<AssistTimer> timers=new List<AssistTimer>();
 static readonly Dictionary<string,int> frNum=new Dictionary<string,int>{{"un",1},{"une",1},{"deux",2},{"trois",3},{"quatre",4},{"cinq",5},{"six",6},{"sept",7},{"huit",8},{"neuf",9},{"dix",10},{"onze",11},{"douze",12},{"treize",13},{"quatorze",14},{"quinze",15},{"seize",16},{"vingt",20},{"vingt-cinq",25},{"vingt cinq",25},{"trente",30},{"quarante",40},{"quarante-cinq",45},{"quarante cinq",45},{"cinquante",50},{"soixante",60},{"quatre-vingt-dix",90}};
 static int ParseNum(string s){return int.TryParse(s,out int n)?n:frNum.TryGetValue(s.ToLowerInvariant(),out n)?n:0;}
 static int ParseDuration(string q,out int endIndex){
  int total=0;endIndex=-1;
  var hm=Regex.Match(q,@"(\d+)\s*h\s*(\d{1,2})\b",I);
  if(hm.Success){endIndex=hm.Index+hm.Length;return int.Parse(hm.Groups[1].Value)*3600+int.Parse(hm.Groups[2].Value)*60;}
  bool hours=false;
  foreach(Match m in Regex.Matches(q,@"\b(\d+|une?|deux|trois|quatre|cinq|six|sept|huit|neuf|dix|onze|douze|treize|quatorze|quinze|seize|vingt(?:[- ]cinq)?|trente|quarante(?:[- ]cinq)?|cinquante|soixante|quatre-vingt-dix)\s*(heures?|h\b|minutes?|mn\b|min\b|secondes?|sec\b|s\b)",I)){
   int n=ParseNum(m.Groups[1].Value);string u=m.Groups[2].Value.ToLowerInvariant();
   if(u.StartsWith("h")){total+=n*3600;hours=true;}else if(u.StartsWith("s"))total+=n;else total+=n*60;endIndex=m.Index+m.Length;}
  var dm=Regex.Match(q,@"et (demie?|quart)\b",I);if(dm.Success&&total>0){total+=dm.Groups[1].Value.StartsWith("quart")?(hours?900:15):(hours?1800:30);endIndex=Math.Max(endIndex,dm.Index+dm.Length);}
  var hh=Regex.Match(q,@"demi[- ]heure|quart d.heure",I);if(hh.Success){total+=hh.Value.StartsWith("demi",StringComparison.OrdinalIgnoreCase)?1800:900;endIndex=Math.Max(endIndex,hh.Index+hh.Length);}
  return total;
 }
 static string Dur(int s){
  if(s>=3600){int h=s/3600,m=(s%3600)/60;return h+" h"+(m>0?" "+m.ToString("00"):"");}
  if(s>=60){int m=s/60,r=s%60;return m+" min"+(r>0?" "+r+" s":"");}
  return s+" s";
 }
 static string TimerCommand(string q){
  bool sleepQ=Regex.IsMatch(q,@"(([ée]tein[sdt]?|coupe|arr[eê]te|mets en veille)\s+(la |le )?(t[ée]l[ée]|tv|t[ée]l[ée]vision|t[ée]l[ée]viseur)|mise en veille|minuterie de veille).{0,30}\bdans\b|\bdans\b.{0,25}([ée]tein\w*|coupe|arr[eê]te)\s+(la |le )?(t[ée]l[ée]|tv)",I);
  bool timerQ=Regex.IsMatch(q,@"\b(minuteur|timer|compte [àa] rebours|chrono|rappelle[- ]moi|pr[ée]viens[- ]moi|r[ée]veille[- ]moi)\b",I);
  bool cancel=Regex.IsMatch(q,@"\b(annule|arr[eê]te|supprime|stop|enl[eè]ve|d[ée]sactive)\b.{0,20}\b(minuteur|timer|minuterie|mise en veille|rappel|compte|extinction|veille)",I);
  bool status=Regex.IsMatch(q,@"(combien de temps|il reste combien|reste-t-il|o[ùu] en est|il en reste).{0,30}(minuteur|timer|minuterie|veille|rappel)|\b(minuteur|timer)\b.{0,20}\b(reste|en est)",I);
  if(!sleepQ&&!timerQ&&!cancel&&!status)return null;
  assistBy="minuteur";
  lock(timers){
   if(cancel){
    bool onlySleep=Regex.IsMatch(q,@"veille|extinction",I);int n=timers.RemoveAll(t=>!onlySleep||t.Sleep);
    return n==0?"Aucun minuteur en cours.":onlySleep?"Mise en veille annulée.":n==1?"Minuteur annulé.":n+" minuteurs annulés.";
   }
   if(status){
    if(timers.Count==0)return "Aucun minuteur en cours.";
    assistModule=new AssistModule{Kind="rows",Rows=timers.OrderBy(t=>t.End).Select(t=>new RowItem{Badge=t.Sleep?"Veille":"Min",BadgeColor=t.Sleep?"E5A00D":"7C5CFF",Title=t.Sleep?"Extinction de la TV":t.Label!=""?t.Label:"Minuteur",Sub=Dur(t.Seconds),Right=Dur(Math.Max(0,(int)(t.End-DateTime.UtcNow).TotalSeconds))+" restant"}).ToList()};
    var f=timers.OrderBy(t=>t.End).First();return "Il reste "+Dur(Math.Max(0,(int)(f.End-DateTime.UtcNow).TotalSeconds))+(f.Sleep?" avant l’extinction de la TV.":" ("+(f.Label!=""?f.Label:"minuteur")+").");
   }
  }
  int secs=ParseDuration(q,out int end);
  if(secs<=0)return sleepQ?"Dans combien de temps veux-tu que la TV s’éteigne ?":"Pour combien de temps ?";
  if(secs>12*3600)return "Je ne gère que des minuteurs de moins de 12 heures.";
  var tm=new AssistTimer{Seconds=secs,End=DateTime.UtcNow.AddSeconds(secs),Sleep=sleepQ};
  if(!sleepQ){
   string after=end>=0&&end<q.Length?q.Substring(end):"";
   var lm=Regex.Match(after,@"^\W*(?:pour\s+|de\s+|d.|qu.il faut\s+|que\s+|qu.)(.{3,})$",I);
   if(!lm.Success)lm=Regex.Match(q,@"(?:rappelle|pr[ée]viens)[- ]moi\s+(?:de\s+|d.)(.{3,}?)\s+dans\b",I);
   tm.Label=lm.Success?lm.Groups[1].Value.Trim().TrimEnd('.','!','?'):"";
   if(tm.Label!="")tm.Label=char.ToUpper(tm.Label[0])+tm.Label.Substring(1);
  }
  lock(timers){if(sleepQ)timers.RemoveAll(t=>t.Sleep);timers.Add(tm);}
  string at=DateTime.Now.AddSeconds(secs).ToString("HH:mm");
  return sleepQ?"La TV s’éteindra dans "+Dur(secs)+", à "+at+".":"Minuteur de "+Dur(secs)+(tm.Label!=""?" pour « "+tm.Label+" »":"")+", fin à "+at+".";
 }
 // Called by the pump timer on the UI thread.
 static void CheckTimers(){
  List<AssistTimer> due;
  lock(timers){
   if(timers.Count==0)return;
   due=timers.Where(t=>DateTime.UtcNow>=t.End).ToList();foreach(var t in due)timers.Remove(t);
   foreach(var t in timers.Where(t=>t.Sleep&&!t.Warned&&t.Seconds>90&&(t.End-DateTime.UtcNow).TotalSeconds<=60)){t.Warned=true;Alert("Mise en veille","La TV s’éteint dans une minute. Dis « annule la mise en veille » pour la garder allumée.","info","0");}
  }
  foreach(var t in due){
   if(t.Sleep){Tlog("assist sleep timer: TV off");Task.Run(()=>{HaPost("/api/services/media_player/media_pause","{\"entity_id\":\""+atvEntity+"\"}");HaPost("/api/services/media_player/turn_off","{\"entity_id\":\""+tvEntity+"\"}");});}
   else{Tlog("assist timer done "+t.Label);Alert(t.Label!=""?t.Label:"Minuteur terminé",t.Label!=""?"C’est l’heure ("+Dur(t.Seconds)+").":"Les "+Dur(t.Seconds)+" sont écoulées.","info","0");}
  }
 }

 // ---------------- TV volume and inputs ----------------
 static readonly Regex askVolume=new Regex(@"\b(monte|augmente|baisse|diminue|r[ée]duis|remonte)\b.{0,12}\b(son|volume)\b|\b(plus|moins) fort\b|\b(son|volume)\b.{0,6}\b(à|a|au)\s*\d{1,3}\b|\b(coupe|mute|enl[eè]ve)\b\s+(le )?son\b|\b(remets|r[ée]tablis|r[ée]active)\b\s+(le )?son\b|^\W*silence\W*$|\bmute\b",I);
 static int savedVolume=-1;
 static string VolumeCommand(string q){
  if(!askVolume.IsMatch(q))return null;
  int cur;try{if(sound_manager_get_master_volume(out cur)!=0)cur=-1;}catch{cur=-1;}
  int step=5;var sm=Regex.Match(q,@"\bde\s+(\d{1,2})\b");if(sm.Success)step=int.Parse(sm.Groups[1].Value);
  int target;string say;assistBy="tv";
  if(Regex.IsMatch(q,@"\b(coupe|mute|enl[eè]ve)\b\s+(le )?son\b|^\W*silence\W*$|\bmute\b",I)){if(cur>0)savedVolume=cur;target=0;say="Son coupé. Dis « remets le son » pour le rétablir.";}
  else if(Regex.IsMatch(q,@"\b(remets|r[ée]tablis|r[ée]active)\b",I)){target=savedVolume>0?savedVolume:15;say="Son remis à "+target+".";}
  else{
   var am=Regex.Match(q,@"\b(?:son|volume)\b.{0,6}\b(?:à|a|au)\s*(\d{1,3})\b",I);
   if(am.Success)target=int.Parse(am.Groups[1].Value);
   else if(cur<0)return "Je n’arrive pas à lire le volume de la TV.";
   else target=Regex.IsMatch(q,@"\b(baisse|diminue|r[ée]duis|moins fort)\b",I)?cur-step:cur+step;
   target=Math.Max(0,Math.Min(100,target));say="Volume à "+target+".";
  }
  pendingRemap.Enqueue("vol:"+target);return say;
 }
 static string SourceCommand(string q){
  var m=Regex.Match(q,@"\b(mets|passe|va|bascule|change)\b.{0,20}\b(hdmi\s*([1-4])|l.apple\s*tv|la t[ée]l[ée](?![\wé])|la tnt|les cha[îi]nes|la t[ée]l[ée]vision)",I);
  if(!m.Success||Regex.IsMatch(q,@"\b(son|volume|dans \d|dans une?\b)",I))return null;
  string v=m.Groups[2].Value.ToLowerInvariant();int src=m.Groups[3].Success?12+int.Parse(m.Groups[3].Value):v.Contains("apple")?13:0;
  string name=src==0?"la TV":src==13?"l’Apple TV (HDMI 1)":"HDMI "+(src-12);
  pendingRemap.Enqueue("src:"+src);assistBy="tv";return "Je passe sur "+name+".";
 }

 // ---------------- search inside an app ----------------
 // "Mets Stranger Things sur Netflix", "cherche du lofi sur YouTube": the title is found on the web, then its link
 // is opened on the Apple TV (Home Assistant asks the Apple TV to open the URL in its app).
 static string AppSearch(string q,ref bool paused){
  if(Regex.IsMatch(q,@"^\W*(qu|quoi|quel|quand|est-ce|combien|pourquoi|comment)\b",I))return null;
  var m=Regex.Match(q,@"\b(?:cherche|trouve|mets|met|lance|joue|regarde|regarder|montre(?:[- ]moi)?|ouvre)\s+(?:moi\s+)?(?:la vid[ée]o\s+|le film\s+|la s[ée]rie\s+|l.[ée]pisode\s+)?(.{2,60}?)\s+(?:sur|dans)\s+(you ?tube|netflix)\b",I);
  if(!m.Success)return null;
  string what=Regex.Replace(m.Groups[1].Value,@"^(du|de la|des|le|la|les|un|une)\s+","",I).Trim();string app=m.Groups[2].Value.ToLowerInvariant().Contains("net")?"Netflix":"YouTube";
  if(what.Length<2)return null;
  string url=null;var sw=Stopwatch.StartNew();
  try{
   foreach(var h in DdgResults(what+(app=="YouTube"?" youtube":" netflix")+" site:"+(app=="YouTube"?"youtube.com":"netflix.com"),10)){
    if(app=="YouTube"){var v=Regex.Match(h[1],@"youtube\.com/watch\?v=([\w-]{11})");if(v.Success){url="https://www.youtube.com/watch?v="+v.Groups[1].Value;break;}}
    else{var t=Regex.Match(h[1],@"netflix\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?title/(\d+)");if(t.Success){url="nflx://www.netflix.com/title/"+t.Groups[1].Value;break;}}
   }
  }catch(Exception x){Tlog("assist appsearch "+x.GetType().Name);}
  Tlog("assist appsearch "+app+" "+(url??"none")+" "+sw.ElapsedMilliseconds+"ms");
  pendingRemap.Enqueue(url!=null&&app!="Netflix"?"atvopen:"+app+"|"+url:"atv:"+app);paused=false;assistBy="apple tv";
  return url!=null?"Je lance « "+what+" » sur "+app+".":"Je n’ai pas trouvé « "+what+" », j’ouvre "+app+".";
 }

 // ---------------- the house, read only ----------------
 static readonly Regex askHomeInfo=new Regex(@"(quelle|combien|il fait|fait-il|est-ce qu.il fait).{0,30}(temp[ée]rature|degr[ée]s|chaud|froid|humidit)|(temp[ée]rature|humidit[ée]).{0,6}\b(dans|du|de la|de l.|des|[àa] la maison|chez moi|de la maison|partout|pi[èe]ces?)\b|quelles? (lumi[èe]res?|lampes?).{0,25}allum|qu.est.ce qui est allum|(lumi[èe]res?|lampes?).{0,20}\b(sont|est|encore)\s+(allum|[ée]teint)|est-ce que .{0,40}\b(allum[ée]e?s?|[ée]teinte?s?|ouverte?s?|ferm[ée]e?s?)\b|f[ée]lix.{0,40}(fini|o[ùu]|batterie|[ée]tat|fait|en train|nettoy|pass|charg)|o[ùu] (est|en est) f[ée]lix|\b(volets?|stores?)\b.{0,20}\b(ouverts?|ferm[ée]s?)\s*\?|(quels?|est-ce que les) (volets|stores)",I);
 const string homeTpl=@"{% set ns=namespace(t=[],l=[],c=[]) %}{% for s in states.sensor|selectattr('attributes.device_class','defined')|selectattr('attributes.device_class','in',['temperature','humidity']) %}{% if area_name(s.entity_id) and 'freebox' not in s.entity_id and s.state not in ['unknown','unavailable'] %}{% set ns.t=ns.t+[[s.attributes.device_class,area_name(s.entity_id),s.state]] %}{% endif %}{% endfor %}{% set gm=namespace(m=[]) %}{% for s in states.light %}{% set gm.m=gm.m+(s.attributes.entity_id|default([],true)|list) %}{% endfor %}{% for s in states.light if 'segment' not in s.entity_id and s.entity_id not in gm.m %}{% set ns.l=ns.l+[[s.name,area_name(s.entity_id)|default('',true),s.state]] %}{% endfor %}{% for s in states.cover %}{% set ns.c=ns.c+[[area_name(s.entity_id)|default(s.name,true),s.state,s.attributes.current_position|default('')]] %}{% endfor %}{{ {'t':ns.t,'l':ns.l,'c':ns.c,'f':[states('vacuum.felix'),states('sensor.felix_batterie'),states('sensor.felix_piece_actuelle'),states('sensor.felix_fin_du_dernier_nettoyage'),states('sensor.felix_progression_du_nettoyage'),states('sensor.felix_surface_de_nettoyage'),states('sensor.felix_erreur_de_l_aspirateur')]}|tojson }}";
 static string ToolHome(string q){
  string js=HaPostJson("/api/template",JsonSerializer.Serialize(new{template=homeTpl}));if(js==null)return null;
  assistBy="maison";
  using(var d=JsonDocument.Parse(js)){
   var root=d.RootElement;
   Func<JsonElement,int,string> S=(a,i)=>i<a.GetArrayLength()?(a[i].ValueKind==JsonValueKind.String?a[i].GetString():a[i].ToString()):"";
   string nq=NormName(q);
   var areas=root.GetProperty("t").EnumerateArray().Select(a=>S(a,1)).Concat(root.GetProperty("l").EnumerateArray().Select(a=>S(a,1))).Concat(root.GetProperty("c").EnumerateArray().Select(a=>S(a,0))).Where(a=>a!="").Distinct().ToList();
   string room=areas.Where(a=>nq.Contains(NormName(a))).OrderByDescending(a=>a.Length).FirstOrDefault();
   if(Regex.IsMatch(q,@"f[ée]lix|aspirat|robot",I)){
    var f=root.GetProperty("f");string st=S(f,0),bat=S(f,1),piece=S(f,2),fin=S(f,3),prog=S(f,4),surf=S(f,5),err=S(f,6);
    string etat=st=="docked"?"à sa base":st=="cleaning"?"en train de nettoyer"+(piece!=""&&piece!="unknown"?" ("+piece+")":""):st=="returning"?"en train de rentrer à sa base":st=="paused"?"en pause":st=="idle"?"à l’arrêt":st=="error"?"en erreur"+(err!=""&&err!="none"?" ("+err+")":""):st;
    string last=DateTime.TryParse(fin,out var fd)?fd.ToLocalTime().ToString(fd.ToLocalTime().Date==DateTime.Today?"'aujourd’hui à' HH'h'mm":"dddd d MMMM 'à' HH'h'mm",fr):"";
    assistModule=new AssistModule{Kind="rows",Rows=new List<RowItem>{
     new RowItem{Badge="Félix",BadgeColor="2FBF71",Title=char.ToUpper(etat[0])+etat.Substring(1),Sub=st=="cleaning"&&prog!=""?"Progression "+prog+" %":"",Right=bat!=""&&bat!="unknown"?"Batterie "+bat+" %":""},
     new RowItem{Badge="Dernier",BadgeColor="7C5CFF",Title=last!=""?"Ménage terminé "+last:"Pas de ménage récent",Right=surf!=""&&surf!="unknown"?surf.Split('.')[0]+" m²":""}}};
    return "Félix est "+etat+(bat!=""&&bat!="unknown"?", batterie "+bat+" %":"")+"."+(last!=""&&st!="cleaning"?" Dernier ménage terminé "+last+".":"");
   }
   if(Regex.IsMatch(q,@"volets?|stores?",I)){
    var cs=root.GetProperty("c").EnumerateArray().Select(a=>new{room=S(a,0),st=S(a,1),pos=S(a,2)}).Where(c=>room==null||c.room==room).ToList();
    if(cs.Count==0)return null;
    Func<string,string,string> word=(st,pos)=>st=="open"?(pos!=""&&pos!="100"?"ouvert à "+pos+" %":"ouvert"):st=="closed"?"fermé":st=="opening"?"en train de s’ouvrir":st=="closing"?"en train de se fermer":st;
    assistModule=new AssistModule{Kind="rows",Rows=cs.Select(c=>new RowItem{Title=c.room,Right=word(c.st,c.pos)}).ToList()};
    return string.Join(" ; ",cs.Select(c=>c.room+" : "+word(c.st,c.pos)))+".";
   }
   if(Regex.IsMatch(q,@"lumi[èe]re|lampe|allum|[ée]teint|n[ée]on|spot",I)){
    var ls=root.GetProperty("l").EnumerateArray().Select(a=>new{name=Regex.Replace(Regex.Replace(S(a,0),@"\s*·\s*(local|cloud)\b",""),@"\s+"," ").Trim(),area=S(a,1),on=S(a,2)=="on",un=S(a,2)=="unavailable"}).Where(l=>!l.un).GroupBy(l=>l.name+"|"+l.area).Select(g=>g.OrderByDescending(x=>x.on).First()).ToList();
    var named=ls.Where(l=>NormName(l.name).Trim().Length>2&&nq.Contains(NormName(l.name))).OrderByDescending(l=>l.name.Length).FirstOrDefault();
    if(named!=null)return (named.on?"Oui, ":"Non, ")+named.name+(named.on?" est allumée.":" est éteinte.");
    var on=ls.Where(l=>l.on&&(room==null||l.area==room)).ToList();
    if(on.Count==0)return room!=null?"Tout est éteint dans la pièce « "+room+" ».":"Aucune lumière n’est allumée.";
    if(on.Count<=6){
     assistModule=new AssistModule{Kind="rows",Rows=on.Select(l=>new RowItem{Badge="●",BadgeColor="E5A00D",Title=l.name,Sub=l.area,Right="allumée"}).ToList()};
     return on.Count+" lumière"+(on.Count>1?"s allumées":" allumée")+(room!=null?" ("+room+")":"")+" : "+string.Join(", ",on.Select(l=>l.name))+".";}
    // many: one row per room
    var rooms=on.GroupBy(l=>l.area!=""?l.area:"Sans pièce").OrderByDescending(g=>g.Count()).ToList();
    assistModule=new AssistModule{Kind="rows",Rows=rooms.Take(6).Select(g=>new RowItem{Badge=g.Count().ToString(),BadgeColor="E5A00D",Title=g.Key,Sub=string.Join(", ",g.Select(l=>l.name)),Right=""}).ToList()};
    return on.Count+" lumières allumées : "+string.Join(", ",rooms.Select(g=>g.Key+" ("+g.Count()+")"))+".";
   }
   var ts=root.GetProperty("t").EnumerateArray().Select(a=>new{dc=S(a,0),area=S(a,1),v=double.TryParse(S(a,2),NumberStyles.Float,CultureInfo.InvariantCulture,out var x)?x:double.NaN}).Where(t=>!double.IsNaN(t.v)).ToList();
   var byRoom=ts.GroupBy(t=>t.area).Where(g=>room==null||g.Key==room).Select(g=>new{area=g.Key,temp=g.Where(x=>x.dc=="temperature").Select(x=>x.v).DefaultIfEmpty(double.NaN).First(),hum=g.Where(x=>x.dc=="humidity").Select(x=>x.v).DefaultIfEmpty(double.NaN).First()}).ToList();
   if(byRoom.Count==0)return room!=null?"Je n’ai pas de capteur dans la pièce « "+room+" ».":null;
   Func<double,string> T=v=>double.IsNaN(v)?"":v.ToString("0.0",fr)+" °C";Func<double,string> H=v=>double.IsNaN(v)?"":Math.Round(v)+" %";
   assistModule=new AssistModule{Kind="rows",Rows=byRoom.Select(r=>new RowItem{Badge=double.IsNaN(r.temp)?"":Math.Round(r.temp)+"°",BadgeColor=r.temp>=24?"E5484D":r.temp<19?"3E8EDE":"2FBF71",Title=r.area,Right=string.Join(" · ",new[]{T(r.temp),H(r.hum)!=""?H(r.hum)+" d’humidité":""}.Where(s=>s!=""))}).ToList()};
   return string.Join(" ; ",byRoom.Select(r=>r.area+" : "+string.Join(", ",new[]{T(r.temp),H(r.hum)!=""?H(r.hum)+" d’humidité":""}.Where(s=>s!=""))))+".";
  }
 }

 // ---------------- TV listings (xmltvfr.fr, French terrestrial channels) ----------------
 sealed class GuideItem{public string Chan="",Icon="",Title="",Sub="";public DateTime Start,Stop;public int Order;}
 static List<GuideItem> guideCache;static DateTime guideAt=DateTime.MinValue,guideDay=DateTime.MinValue;
 static readonly Regex askGuide=new Regex(@"(programme|au programme|guide).{0,15}\b(t[ée]l[ée]|tv)\b|(qu.est.ce qu.il y a|qu.est.ce qui passe|quoi|que regarder|il y a quoi).{0,30}(\b(t[ée]l[ée]|tv)\b|sur (tf1|france ?[2-5]|m6|arte|canal\+?|tmc|w9|tfx|gulli|c8|6ter))|ce soir (à|a|sur) la t[ée]l[ée]|\bsur (tf1|france ?[2-5]|m6|arte|canal\+?|tmc|w9|tfx|gulli|6ter)\b.{0,20}(ce soir|maintenant|en ce moment)|(ce soir|maintenant|en ce moment).{0,25}\bsur (tf1|france ?[2-5]|m6|arte|canal\+?|tmc|w9|tfx|gulli|6ter)\b",I);
 static List<GuideItem> LoadGuide(){
  if(guideCache!=null&&guideDay==DateTime.Today&&(DateTime.UtcNow-guideAt).TotalHours<6)return guideCache;
  var sw=Stopwatch.StartNew();var chans=new Dictionary<string,string[]>();var order=new Dictionary<string,int>();var list=new List<GuideItem>();
  DateTime from=DateTime.Today.AddHours(4),to=DateTime.Today.AddDays(1).AddHours(4);
  using(var c=WebClient(20)){
   Stream raw;
   try{var bytes=c.GetByteArrayAsync("https://xmltvfr.fr/xmltv/xmltv_tnt.xml.gz").GetAwaiter().GetResult();raw=new System.IO.Compression.GZipStream(new MemoryStream(bytes),System.IO.Compression.CompressionMode.Decompress);raw.ReadByte();raw=new System.IO.Compression.GZipStream(new MemoryStream(bytes),System.IO.Compression.CompressionMode.Decompress);}
   catch(Exception x){Tlog("assist guide gz "+x.GetType().Name);raw=new MemoryStream(c.GetByteArrayAsync("https://xmltvfr.fr/xmltv/xmltv_tnt.xml").GetAwaiter().GetResult());}
   using(raw)using(var xr=XmlReader.Create(raw,new XmlReaderSettings{DtdProcessing=DtdProcessing.Ignore,IgnoreWhitespace=true})){
    xr.MoveToContent();
    while(!xr.EOF){
     if(xr.NodeType!=XmlNodeType.Element){xr.Read();continue;}
     if(xr.Name=="channel"){var el=(XElement)XNode.ReadFrom(xr);string id=(string)el.Attribute("id")??"";chans[id]=new[]{(string)el.Element("display-name")??id,(string)el.Element("icon")?.Attribute("src")??""};order[id]=order.Count;continue;}
     if(xr.Name=="programme"){
      string cs=xr.GetAttribute("channel")??"";DateTime st,sp;
      if(!TryXmltvTime(xr.GetAttribute("start"),out st)||!TryXmltvTime(xr.GetAttribute("stop"),out sp)||sp<from||st>to){xr.Skip();continue;}
      var el=(XElement)XNode.ReadFrom(xr);
      string sub=(string)el.Element("sub-title")??"";string cat=(string)el.Element("category")??"";
      chans.TryGetValue(cs,out var ch);
      list.Add(new GuideItem{Chan=ch!=null?ch[0]:cs,Icon=ch!=null?ch[1]:"",Title=(string)el.Element("title")??"",Sub=sub!=""?sub:cat,Start=st,Stop=sp,Order=order.TryGetValue(cs,out int o)?o:999});
      continue;
     }
     xr.Read();
    }
   }
  }
  Tlog("assist guide "+list.Count+" programmes "+sw.ElapsedMilliseconds+"ms");
  guideCache=list;guideAt=DateTime.UtcNow;guideDay=DateTime.Today;return list;
 }
 static bool TryXmltvTime(string s,out DateTime t){
  t=default;if(string.IsNullOrEmpty(s))return false;
  if(DateTimeOffset.TryParseExact(s.Trim(),"yyyyMMddHHmmss zzz",CultureInfo.InvariantCulture,DateTimeStyles.None,out var o)){t=o.LocalDateTime;return true;}
  return false;
 }
 static string ToolGuide(string q){
  var all=LoadGuide();if(all.Count==0)return null;
  assistBy="programme tv";
  string nq=NormName(q);
  var chanNames=all.Select(g=>g.Chan).Distinct().ToList();
  string chan=chanNames.Where(c=>{string n=NormName(c);return n.Trim().Length>1&&nq.Contains(n);}).OrderByDescending(c=>c.Length).FirstOrDefault();
  bool now=Regex.IsMatch(q,@"maintenant|en ce moment|actuellement|là",I);
  DateTime at=now?DateTime.Now:Regex.IsMatch(q,@"apr[eè]s[- ]midi",I)?DateTime.Today.AddHours(15):Regex.IsMatch(q,@"\bmatin\b",I)?DateTime.Today.AddHours(9):DateTime.Today.AddHours(21).AddMinutes(5);
  if(!now&&at<DateTime.Now&&!Regex.IsMatch(q,@"ce soir",I))at=DateTime.Now;
  if(chan!=null){
   var items=all.Where(g=>g.Chan==chan&&g.Stop>at).OrderBy(g=>g.Start).Take(5).ToList();if(items.Count==0)return "Plus rien au programme de "+chan+" aujourd’hui.";
   assistModule=new AssistModule{Kind="rows",Rows=items.Select(g=>new RowItem{Image=g.Icon,Badge=g.Icon==""?chan:"",Title=g.Title,Sub=g.Sub,Right=g.Start.ToString("HH:mm")}).ToList()};
   return chan+(now?" en ce moment : ":" : ")+items[0].Title+(items[0].Sub!=""?" ("+items[0].Sub+")":"")+" à "+items[0].Start.ToString("HH'h'mm")+(items.Count>1?", puis "+items[1].Title+" à "+items[1].Start.ToString("HH'h'mm"):"")+".";
  }
  // one programme per channel: the one on at that time (prime time: the first starting from 20:45)
  var pick=all.GroupBy(g=>g.Chan).Select(g=>now?g.FirstOrDefault(x=>x.Start<=at&&x.Stop>at):g.Where(x=>x.Start>=at.AddMinutes(-25)&&x.Start<=at.AddMinutes(40)&&(x.Stop-x.Start).TotalMinutes>=40).OrderBy(x=>x.Start).FirstOrDefault()??g.Where(x=>x.Start>=at.AddMinutes(-25)&&x.Start<=at.AddMinutes(60)).OrderByDescending(x=>(x.Stop-x.Start).TotalMinutes).FirstOrDefault()??g.FirstOrDefault(x=>x.Start<=at&&x.Stop>at)).Where(x=>x!=null).OrderBy(x=>x.Order).ToList();
  if(pick.Count==0)return null;
  assistModule=new AssistModule{Kind="rows",Rows=pick.Take(7).Select(g=>new RowItem{Image=g.Icon,Badge=g.Icon==""?g.Chan:"",Title=g.Title,Sub=g.Chan+(g.Sub!=""?" · "+g.Sub:""),Right=g.Start.ToString("HH:mm")}).ToList()};
  return (now?"En ce moment : ":"Ce soir : ")+string.Join(" ; ",pick.Take(5).Select(g=>g.Chan+" — "+g.Title))+".";
 }

 // ---------------- news ----------------
 static readonly Regex askNews=new Regex(@"^\W*(?:et\s+)?(?:les |quelles sont les |donne[- ]moi les |c.est quoi les |dis[- ]moi les |lis[- ]moi les |montre[- ]moi les )?(?:derni[èe]res |grands? |gros )?(infos?|actualit[ée]s?|actus?|nouvelles|news|titres|journal)\b(?!.{0,4}\b(sur|concernant|[àa] propos)\b)|quoi de neuf\b",I);
 static string ToolNews(string q){
  var n=FetchNews();if(n==null||n.Sections.Count==0)return null;
  assistBy="actualités";
  string want=Regex.IsMatch(q,@"\bparis\b",I)?"Paris":Regex.IsMatch(q,@"orl[ée]ans|ch[ée]cy",I)?"Orléans":Regex.IsMatch(q,@"new york",I)?"New York":Regex.IsMatch(q,@"monde|international",I)?"Monde":Regex.IsMatch(q,@"bourse|[ée]conomi",I)?"Bourse":null;
  var secs=want!=null?n.Sections.Where(s=>s.Name==want).ToList():new[]{"France","Monde","Paris"}.Select(x=>n.Sections.FirstOrDefault(s=>s.Name==x)).Where(s=>s!=null).ToList();
  var items=new List<NewsArticle>();
  for(int i=0;i<6&&items.Count<6;i++)foreach(var s in secs)if(i<s.Items.Count&&items.Count<6)items.Add(s.Items[i]);
  if(items.Count==0)return null;
  assistModule=new AssistModule{Kind="rows",Rows=items.Select(a=>new RowItem{Image=a.Image,Title=a.Title,Sub=a.Source,Right=DateTime.TryParse(a.Published,out var p)?p.ToLocalTime().ToString("HH:mm"):""}).ToList()};
  return (want!=null?"Les titres ("+want+") : ":"Les titres du moment : ")+string.Join(" ; ",items.Take(3).Select(a=>a.Title))+".";
 }

 // ---------------- football (ESPN's public API) ----------------
 static readonly string[] footLeagues={"fra.1","uefa.champions","eng.1","esp.1","ita.1","ger.1"};
 static readonly Dictionary<string,string> leagueNames=new Dictionary<string,string>{{"fra.1","Ligue 1"},{"uefa.champions","Ligue des champions"},{"eng.1","Premier League"},{"esp.1","Liga"},{"ita.1","Serie A"},{"ger.1","Bundesliga"}};
 static readonly string[][] teamAliases={new[]{"psg","Paris Saint-Germain"},new[]{"paris sg","Paris Saint-Germain"},new[]{"paris saint germain","Paris Saint-Germain"},new[]{"om","Marseille"},new[]{"ol","Lyon"},new[]{"losc","Lille"},new[]{"barca","Barcelona"},new[]{"barça","Barcelona"},new[]{"real","Real Madrid"},new[]{"atletico","Atlético Madrid"},new[]{"bayern","Bayern Munich"},new[]{"city","Manchester City"},new[]{"united","Manchester United"},new[]{"juve","Juventus"},new[]{"inter","Internazionale"},new[]{"milan","AC Milan"},new[]{"dortmund","Borussia Dortmund"},new[]{"asse","Saint-Etienne"},new[]{"saint etienne","Saint-Etienne"}};
 sealed class Team{public string Id="",League="",Name="",Short="",Logo="";}
 static List<Team> teamIndex;
 static readonly Regex askSports=new Regex(@"\b(score|r[ée]sultats?|match|matchs|joue|jouent|a gagn[ée]|ont gagn[ée]|a perdu|classement|contre qui|ligue 1|ligue des champions|premier league|liga|serie a|bundesliga)\b",I);
 static List<Team> Teams(){
  if(teamIndex!=null)return teamIndex;
  var list=new List<Team>();
  using(var c=WebClient(8)){
   var tasks=footLeagues.Select(l=>Task.Run(()=>{try{return (l,c.GetStringAsync("https://site.api.espn.com/apis/site/v2/sports/soccer/"+l+"/teams").GetAwaiter().GetResult());}catch{return (l,(string)null);}})).ToArray();
   Task.WaitAll(tasks,10000);
   foreach(var t in tasks){if(!t.IsCompleted||t.Result.Item2==null)continue;
    using(var d=JsonDocument.Parse(t.Result.Item2))foreach(var x in d.RootElement.GetProperty("sports")[0].GetProperty("leagues")[0].GetProperty("teams").EnumerateArray()){
     var tm=x.GetProperty("team");string id=Str(tm,"id");if(list.Any(z=>z.Id==id&&z.League!="uefa.champions"))continue;list.RemoveAll(z=>z.Id==id);
     string logo="";if(tm.TryGetProperty("logos",out var lg)&&lg.GetArrayLength()>0)logo=Str(lg[0],"href");
     list.Add(new Team{Id=id,League=t.Result.Item1,Name=Str(tm,"displayName"),Short=Str(tm,"shortDisplayName"),Logo=logo});}}
  }
  if(list.Count>0)teamIndex=list;return list;
 }
 static Team FindTeam(string q){
  var teams=Teams();string nq=NormName(q);
  foreach(var a in teamAliases)if(nq.Contains(NormName(a[0]))){var t=teams.FirstOrDefault(x=>x.Name.Equals(a[1],StringComparison.OrdinalIgnoreCase)||x.Name.StartsWith(a[1],StringComparison.OrdinalIgnoreCase));if(t!=null)return t;}
  return teams.Select(t=>new{t,n=new[]{t.Name,t.Short}.Select(NormName).Where(n=>n.Trim().Length>2&&nq.Contains(n)).Select(n=>n.Length).DefaultIfEmpty(0).Max()}).Where(x=>x.n>0).OrderByDescending(x=>x.n).Select(x=>x.t).FirstOrDefault();
 }
 static string ToolSports(string q){
  var sw=Stopwatch.StartNew();
  string league=leagueNames.FirstOrDefault(k=>Regex.IsMatch(q,Regex.Escape(k.Value),I)).Key;
  if(Regex.IsMatch(q,@"classement",I)){
   if(league==null)league="fra.1";
   using(var c=WebClient(8)){string js=c.GetStringAsync("https://site.api.espn.com/apis/v2/sports/soccer/"+league+"/standings").GetAwaiter().GetResult();
    using(var d=JsonDocument.Parse(js)){var entries=d.RootElement.GetProperty("children")[0].GetProperty("standings").GetProperty("entries").EnumerateArray().ToList();
     Func<JsonElement,string,string> stat=(e,n)=>e.GetProperty("stats").EnumerateArray().Where(s=>Str(s,"name")==n).Select(s=>Str(s,"displayValue")).FirstOrDefault()??"";
     var srows=entries.Select(e=>new{e,rank=int.TryParse(stat(e,"rank"),out int r)?r:99}).OrderBy(x=>x.rank).Take(6).Select(x=>{var tm=x.e.GetProperty("team");string logo=tm.TryGetProperty("logos",out var lg)&&lg.GetArrayLength()>0?Str(lg[0],"href"):"";return new RowItem{Badge=x.rank.ToString(),BadgeColor="7C5CFF",Image="",Title=Str(tm,"displayName"),Sub=stat(x.e,"gamesPlayed")+" matchs",Right=stat(x.e,"points")+" pts"};}).ToList();
     assistBy="sports";assistModule=new AssistModule{Kind="rows",Rows=srows};
     return "Classement "+leagueNames[league]+" : "+string.Join(", ",srows.Take(3).Select(r=>r.Badge+". "+r.Title+" ("+r.Right+")"))+".";}}
  }
  var team=FindTeam(q);if(team==null)return null;
  var evs=new List<(DateTime date,string comp,string home,string away,string hs,string aws,string state,string detail,string oppLogo)>();
  using(var c=WebClient(8)){
   var urls=new[]{team.League,"uefa.champions"}.Distinct().SelectMany(l=>new[]{"https://site.api.espn.com/apis/site/v2/sports/soccer/"+l+"/teams/"+team.Id+"/schedule","https://site.api.espn.com/apis/site/v2/sports/soccer/"+l+"/teams/"+team.Id+"/schedule?fixture=true"}).ToArray();
   var tasks=urls.Select(u=>Task.Run(()=>{try{return c.GetStringAsync(u).GetAwaiter().GetResult();}catch{return null;}})).ToArray();Task.WaitAll(tasks,10000);
   var seen=new HashSet<string>();
   foreach(var t in tasks){if(!t.IsCompleted||t.Result==null)continue;
    using(var d=JsonDocument.Parse(t.Result)){if(!d.RootElement.TryGetProperty("events",out var es))continue;
     foreach(var e in es.EnumerateArray()){
      if(!seen.Add(Str(e,"id")))continue;
      var cp=e.GetProperty("competitions")[0];var cs=cp.GetProperty("competitors").EnumerateArray().ToList();if(cs.Count<2)continue;
      var home=cs.FirstOrDefault(x=>Str(x,"homeAway")=="home");var away=cs.FirstOrDefault(x=>Str(x,"homeAway")=="away");if(home.ValueKind==JsonValueKind.Undefined)home=cs[0];if(away.ValueKind==JsonValueKind.Undefined)away=cs[1];
      Func<JsonElement,string> score=x=>x.TryGetProperty("score",out var s)?(s.ValueKind==JsonValueKind.Object?Str(s,"displayValue"):s.ValueKind==JsonValueKind.String?s.GetString():""):"";
      Func<JsonElement,string> nm=x=>{var tt=x.GetProperty("team");string sh=Str(tt,"shortDisplayName");return sh!=""?sh:Str(tt,"displayName");};
      var opp=Str(home.GetProperty("team"),"id")==team.Id?away:home;string ol="";var ot=opp.GetProperty("team");if(ot.TryGetProperty("logos",out var lg)&&lg.GetArrayLength()>0)ol=Str(lg[0],"href");else ol=Str(ot,"logo");
      var stt=cp.GetProperty("status").GetProperty("type");
      string comp=e.TryGetProperty("league",out var le)&&le.ValueKind==JsonValueKind.Object?Str(le,"abbreviation"):"";if(comp=="")comp=e.TryGetProperty("seasonType",out var sty)?Str(sty,"name"):"";
      comp=Regex.Replace(comp,@"^\d{4}-\d{2}\s*","");
      if(!DateTime.TryParse(Str(e,"date"),CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal,out var dt))continue;
      evs.Add((dt.ToLocalTime(),comp,nm(home),nm(away),score(home),score(away),Str(stt,"state"),Str(stt,"shortDetail"),ol));
     }}}
  }
  assistBy="sports";
  var past=evs.Where(e=>e.state=="post").OrderByDescending(e=>e.date).ToList();var live=evs.FirstOrDefault(e=>e.state=="in");var next=evs.Where(e=>e.state=="pre"&&e.date>DateTime.Now.AddHours(-3)).OrderBy(e=>e.date).ToList();
  var rows=new List<RowItem>();
  Func<(DateTime date,string comp,string home,string away,string hs,string aws,string state,string detail,string oppLogo),string> line=e=>e.state=="pre"?e.home+" – "+e.away:e.home+" "+e.hs+" – "+e.aws+" "+e.away;
  if(live.home!=null)rows.Add(new RowItem{Image=live.oppLogo,Title=line(live),Sub=live.comp,Right="En direct "+live.detail});
  foreach(var e in past.Take(2))rows.Add(new RowItem{Image=e.oppLogo,Title=line(e),Sub=e.comp+" · "+e.date.ToString("d MMM",fr),Right="Terminé"});
  foreach(var e in next.Take(2))rows.Add(new RowItem{Image=e.oppLogo,Title=line(e),Sub=e.comp,Right=e.date.ToString("ddd d MMM HH:mm",fr)});
  Tlog("assist sports "+team.Name+" "+evs.Count+" matches "+sw.ElapsedMilliseconds+"ms");
  if(rows.Count==0)return "Je ne trouve pas de match pour "+team.Name+".";
  assistModule=new AssistModule{Kind="rows",Rows=rows};
  var sb=new StringBuilder();
  if(live.home!=null)sb.Append("En direct : "+line(live)+" ("+live.detail+"). ");
  bool askNext=Regex.IsMatch(q,@"quand|prochain|joue|jouent|contre qui",I);
  if(past.Count>0&&(!askNext||live.home!=null||next.Count==0))sb.Append("Dernier match : "+line(past[0])+" ("+past[0].comp+", "+past[0].date.ToString("d MMMM",fr)+"). ");
  if(next.Count>0)sb.Append("Prochain : "+line(next[0])+", "+next[0].date.ToString("dddd d MMMM 'à' HH'h'mm",fr)+".");
  return sb.ToString().Trim();
 }

 // ---------------- Wikipedia (people, places, things with a proper name) ----------------
 static readonly Regex askWho=new Regex(@"^\W*(?:et\s+)?(?:qui (?:est|était|c.est|sont|étaient)|c.est qui|parle[- ]moi d[eu]?|parle[- ]moi de l.|raconte[- ]moi qui est|o[ùu] se trouve|o[ùu] est situ[ée]e?|qu.est[- ]ce que c.est que|c.est quoi)\s+(.{2,60}?)\s*\??$",I);
 static string ToolWiki(string q){
  var m=askWho.Match(q);if(!m.Success)return null;
  string subj=Regex.Replace(m.Groups[1].Value.Trim(),@"^(le |la |les |l.|un |une )","",I).Trim();
  if(subj.Length<2||!char.IsUpper(subj[0]))return null;
  var sw=Stopwatch.StartNew();
  try{using(var c=WebClient(6)){
   c.DefaultRequestHeaders.UserAgent.Clear();c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent","BelAirOS-TV/1.0 (home TV assistant)");
   string sj=c.GetStringAsync("https://fr.wikipedia.org/w/api.php?action=query&list=search&srlimit=1&format=json&utf8=1&srsearch="+Uri.EscapeDataString(subj)).GetAwaiter().GetResult();
   string title;using(var d=JsonDocument.Parse(sj)){var hits=d.RootElement.GetProperty("query").GetProperty("search");if(hits.GetArrayLength()==0)return null;title=Str(hits[0],"title");}
   string js=c.GetStringAsync("https://fr.wikipedia.org/api/rest_v1/page/summary/"+Uri.EscapeDataString(title.Replace(' ','_'))).GetAwaiter().GetResult();
   using(var d=JsonDocument.Parse(js)){
    var r=d.RootElement;if(Str(r,"type")=="disambiguation")return null;
    string ex=Str(r,"extract");if(ex=="")return null;
    // the first two sentences, without the pronunciation and birth-date brackets
    ex=Regex.Replace(ex,@"\s*\([^()]{0,120}\)","");
    var sents=Regex.Split(ex,@"(?<=[.!?])\s+(?=[A-ZÀ-Ý])");string text=sents[0];if(sents.Length>1&&text.Length+sents[1].Length<380)text+=" "+sents[1];
    string img=r.TryGetProperty("thumbnail",out var th)?Str(th,"source"):"";
    assistBy="wikipédia";assistModule=new AssistModule{Kind="wiki",Title=Str(r,"title"),Sub=Str(r,"description"),Image=img};
    Tlog("assist wiki "+title+" "+sw.ElapsedMilliseconds+"ms");
    return text;
   }}}
  catch(Exception x){Tlog("assist wiki "+x.GetType().Name+" "+sw.ElapsedMilliseconds+"ms");return null;}
 }

 // ---------------- calendar (Google calendars in Home Assistant) ----------------
 static readonly Regex askAgenda=new Regex(@"\b(agenda|calendrier|rendez-vous|rdv|planning)\b|qu.est.ce que j.ai\b.{0,25}(aujourd|demain|ce soir|cette semaine|ce week|lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche|de pr[ée]vu|pr[ée]vu)|j.ai quoi\b.{0,20}(aujourd|demain|ce soir|cette semaine|ce week|de pr[ée]vu)|qu.est.ce qui est pr[ée]vu|mes (prochains )?(rendez-vous|[ée]v[ée]nements)",I);
 static string ToolAgenda(string q){
  DateTime d0=DateTime.Today,from=d0,to=d0.AddDays(1);string label="aujourd’hui";
  var wm=Regex.Match(q,@"\b(lundi|mardi|mercredi|jeudi|vendredi|samedi|dimanche)\b",I);string[] wd={"dimanche","lundi","mardi","mercredi","jeudi","vendredi","samedi"};
  if(Regex.IsMatch(q,@"apr[eè]s[- ]demain",I)){from=d0.AddDays(2);to=from.AddDays(1);label="après-demain";}
  else if(Regex.IsMatch(q,@"\bdemain\b",I)){from=d0.AddDays(1);to=from.AddDays(1);label="demain";}
  else if(Regex.IsMatch(q,@"week[- ]?end",I)){int sat=(6-(int)d0.DayOfWeek+7)%7;from=d0.DayOfWeek==DayOfWeek.Sunday?d0:d0.AddDays(sat);to=d0.DayOfWeek==DayOfWeek.Sunday?d0.AddDays(1):from.AddDays(2);label="ce week-end";}
  else if(Regex.IsMatch(q,@"semaine|prochains|[àa] venir",I)){from=d0;to=d0.AddDays(7);label="ces 7 prochains jours";}
  else if(wm.Success){from=d0.AddDays((Array.IndexOf(wd,wm.Value.ToLowerInvariant())-(int)d0.DayOfWeek+7)%7);to=from.AddDays(1);label=wm.Value.ToLowerInvariant();}
  string cl=HaPostJson("/api/template",JsonSerializer.Serialize(new{template="{{ states.calendar|map(attribute='entity_id')|list|tojson }}|{{ states.calendar|map(attribute='name')|list|tojson }}"}));
  if(cl==null)return null;var parts=cl.Split('|');
  List<string> ids,names;try{ids=JsonSerializer.Deserialize<List<string>>(parts[0]);names=JsonSerializer.Deserialize<List<string>>(parts[1]);}catch{return null;}
  string[] colors={"7C5CFF","2FBF71","E5A00D","3E8EDE"};
  var evs=new List<(DateTime start,bool allDay,string title,string cal,string color,string where)>();
  for(int i=0;i<ids.Count;i++){
   string cal=string.Join(" ",(names[i]??"").Split(' ').Where(w=>!w.Contains('@'))).Trim();
   string js=HaGet("/api/calendars/"+ids[i]+"?start="+from.ToString("yyyy-MM-ddTHH:mm:ss")+"&end="+to.ToString("yyyy-MM-ddTHH:mm:ss"));if(js==null)continue;
   try{using(var d=JsonDocument.Parse(js))foreach(var e in d.RootElement.EnumerateArray()){
    var st=e.GetProperty("start");bool allDay=!st.TryGetProperty("dateTime",out var dtp);string sv=allDay?Str(st,"date"):dtp.GetString();
    if(!DateTime.TryParse(sv,CultureInfo.InvariantCulture,allDay?DateTimeStyles.None:DateTimeStyles.AdjustToUniversal,out var sdt))continue;if(!allDay)sdt=sdt.ToLocalTime();
    evs.Add((sdt,allDay,Str(e,"summary"),cal,colors[i%colors.Length],Str(e,"location")));}}catch{}
  }
  assistBy="agenda";
  evs=evs.OrderBy(e=>e.start.Date).ThenBy(e=>e.allDay?0:1).ThenBy(e=>e.start).ToList();
  string Label=char.ToUpper(label[0])+label.Substring(1);
  if(evs.Count==0)return "Rien de prévu "+label+".";
  bool multi=(to-from).TotalDays>1;
  assistModule=new AssistModule{Kind="rows",Rows=evs.Take(6).Select(e=>new RowItem{Badge=e.allDay?"Jour":e.start.ToString("HH:mm"),BadgeColor=e.color,Title=e.title,Sub=string.Join(" · ",new[]{multi?e.start.ToString("dddd d",fr):"",e.cal,e.where}.Where(s=>!string.IsNullOrEmpty(s))),Right=""}).ToList()};
  return Label+" : "+evs.Count+" événement"+(evs.Count>1?"s":"")+" — "+string.Join(" ; ",evs.Take(4).Select(e=>(multi?e.start.ToString("dddd",fr)+" ":"")+(e.allDay?"":e.start.ToString("HH'h'mm")+" ")+e.title))+".";
 }

 // ---------------- web search for the chat ----------------
 static string assistWebSources="";
 static readonly Regex noWeb=new Regex(@"^\W*(bonjour|salut|merci|ok|d.accord|coucou|bonsoir)\b|\b(blague|po[eè]me|histoire dr[ôo]le|invente|imagine|[ée]cris[- ]moi|r[ée]dige|traduis|calcule|combien (font|fait))\b|\d+\s*(x|fois|\*|\+|plus|moins|divis)\s*\d",I);
 static readonly Regex forceWeb=new Regex(@"cherche (sur|dans) (internet|le web|google|le net)|sur internet|en ligne|sur le web|actualit|derni[èe]res? nouvelles",I);
 static bool NeedsWeb(string q){
  if(forceWeb.IsMatch(q))return true;
  if(q.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<4||noWeb.IsMatch(q))return false;
  if(Regex.IsMatch(q,@"^\W*(et |mais |pourquoi [çc]a|tu peux d[ée]velopper|explique[- ]moi (mieux|[çc]a)|r[ée]sume)",I))return false; // a follow-up on the previous answer
  return true;
 }
 static string CleanQuery(string q){
  string s=Regex.Replace(q,@"^\W*(dis[- ]moi|est-ce que tu sais|tu sais|tu peux me dire|peux-tu me dire|cherche (sur|dans) (internet|le web|google|le net)( pour moi)?|je voudrais savoir|j.aimerais savoir|s.il te pla[iî]t)\s*","",I);
  s=Regex.Replace(s,@"\b(s.il te pla[iî]t|sur internet|sur le web|en ligne)\b","",I).Trim(' ','?','!','.',',');
  if(Regex.IsMatch(s,@"\b(actuel|actuelle|actuellement|en ce moment|aujourd.hui|cette ann[ée]e|dernier|derni[èe]re|r[ée]cent|prochain|prochaine)\b",I)&&!Regex.IsMatch(s,@"20\d\d"))s+=" "+DateTime.Now.Year;
  return s;
 }
 // DuckDuckGo's HTML results: [title, url, snippet]
 static List<string[]> DdgResults(string query,int max){
  var res=new List<string[]>();
  using(var c=new HttpClient{Timeout=TimeSpan.FromSeconds(5)}){
   c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent","Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15");
   string html=c.GetStringAsync("https://html.duckduckgo.com/html/?kl=fr-fr&q="+Uri.EscapeDataString(query)).GetAwaiter().GetResult();
   foreach(Match m in Regex.Matches(html,"class=\"result__a\"[^>]*href=\"([^\"]+)\"[^>]*>(.*?)</a>(?:.*?class=\"result__snippet\"[^>]*>(.*?)</a>)?",RegexOptions.Singleline)){
    string href=WebUtility.HtmlDecode(m.Groups[1].Value);var u=Regex.Match(href,"uddg=([^&]+)");string url=u.Success?Uri.UnescapeDataString(u.Groups[1].Value):href.StartsWith("//")?"https:"+href:href;
    if(url.Contains("duckduckgo.com"))continue;
    res.Add(new[]{WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value,"<.*?>","")).Trim(),url,WebUtility.HtmlDecode(Regex.Replace(m.Groups[3].Value,"<.*?>","")).Trim()});
    if(res.Count>=max)break;
   }
  }
  return res;
 }
 static string Host(string url){try{return new Uri(url).Host.Replace("www.","");}catch{return "";}}
 // The paragraphs of a page that share the most words with the question, up to ~1200 characters.
 static string PageText(string url,string query){
  try{
   using(var cts=new CancellationTokenSource(2600))using(var c=new HttpClient{Timeout=TimeSpan.FromSeconds(3)}){
    c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent","Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15");
    c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language","fr-FR,fr;q=0.9");
    using(var resp=c.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,cts.Token).GetAwaiter().GetResult()){
     if(!resp.IsSuccessStatusCode)return null;string ct=resp.Content.Headers.ContentType?.MediaType??"";if(ct!=""&&!ct.Contains("html"))return null;
     var st=resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult();var buf=new byte[400*1024];int n=0,r;
     while(n<buf.Length&&(r=st.ReadAsync(buf,n,buf.Length-n,cts.Token).GetAwaiter().GetResult())>0)n+=r;
     string html=Encoding.UTF8.GetString(buf,0,n);
     html=Regex.Replace(html,@"<(script|style|noscript|svg|nav|header|footer|aside|form)\b[^>]*>.*?</\1>"," ",RegexOptions.Singleline|RegexOptions.IgnoreCase);
     var paras=Regex.Matches(html,@"<(p|li|h[1-3]|td|dd)\b[^>]*>(.*?)</\1>",RegexOptions.Singleline|RegexOptions.IgnoreCase).Select(m=>Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value,"<.*?>"," ")),@"\s+"," ").Trim()).Where(t=>t.Length>40).ToList();
     var kw=Regex.Matches(query.ToLowerInvariant(),@"[\p{L}\d]{4,}").Select(m=>m.Value).Distinct().ToList();
     var best=paras.Select((t,i)=>new{t,i,s=kw.Count(k=>t.ToLowerInvariant().Contains(k))}).Where(x=>x.s>0).OrderByDescending(x=>x.s).ThenBy(x=>x.i).Take(6).OrderBy(x=>x.i);
     var sb=new StringBuilder();foreach(var x in best){if(sb.Length+x.t.Length>1200)break;sb.Append(x.t).Append(' ');}
     return sb.Length>0?sb.ToString().Trim():null;
    }}
  }catch{return null;}
 }
 static string WebContext(string q){
  var sw=Stopwatch.StartNew();string query=CleanQuery(q);assistWebSources="";
  try{
   var hits=DdgResults(query,6);if(hits.Count==0){Tlog("assist web 0 results "+sw.ElapsedMilliseconds+"ms");return null;}
   var pages=hits.Where(h=>!Regex.IsMatch(h[1],@"youtube\.|facebook\.|instagram\.|tiktok\.|twitter\.|x\.com|\.pdf($|\?)",I)).Take(2).ToList();
   var tasks=pages.Select(p=>Task.Run(()=>PageText(p[1],query))).ToArray();Task.WaitAll(tasks,2800);
   var sb=new StringBuilder("Résultats de recherche :\n");
   foreach(var h in hits.Take(5))sb.Append("- ").Append(h[0]).Append(" (").Append(Host(h[1])).Append(") : ").Append(h[2]).Append('\n');
   int got=0;for(int i=0;i<tasks.Length;i++)if(tasks[i].IsCompleted&&tasks[i].Result!=null){sb.Append("\nExtrait de ").Append(Host(pages[i][1])).Append(" :\n").Append(tasks[i].Result).Append('\n');got++;}
   assistWebSources=string.Join(", ",hits.Take(3).Select(h=>Host(h[1])).Where(h=>h!="").Distinct());
   Tlog("assist web "+hits.Count+" results, "+got+" pages "+sw.ElapsedMilliseconds+"ms");
   return sb.ToString();
  }catch(Exception x){Tlog("assist web "+x.GetType().Name+" "+sw.ElapsedMilliseconds+"ms");return null;}
 }

 // ---------------- extra cards ----------------
 static int ModuleHeightMore(AssistModule m){return m.Kind=="screen"?(m.Recipes?430:300):m.Kind=="rows"?Math.Min(6,m.Rows.Count)*56:m.Kind=="wiki"?236:m.Kind=="route"?(m.Map!=null?MapH+12:0)+Math.Min(7,m.Rows.Count)*56:-1;}
 static bool BuildModuleMore(View box,AssistModule m,int w){
  var dim=new Color(1,1,1,.6f);var faint=new Color(1,1,1,.08f);
  int y0=0,maxRows=6;
  if(m.Kind=="route"){
   maxRows=7;
   if(m.Map!=null){
    var frame=new View{Size2D=new Size2D(w,MapH),BackgroundColor=new Color("#202024"),CornerRadius=new Vector4(16,16,16,16),ClippingMode=ClippingModeType.ClipChildren};
    int ox=(w-MapW)/2;
    foreach(var t in m.Map.Tiles)frame.Add(new ImageView{ResourceUrl=t.Item1,Position2D=new Position2D(ox+t.Item2,t.Item3),Size2D=new Size2D(256,256),FittingMode=FittingModeType.ScaleToFill});
    if(m.Map.Svg!="")frame.Add(new ImageView{ResourceUrl=m.Map.Svg,Position2D=new Position2D(ox,0),Size2D=new Size2D(MapW,MapH)});
    foreach(var l in m.Map.Labels){int lw=Math.Min(260,18+l.Item1.Length*10),lx=Math.Max(6,Math.Min(w-lw-6,ox+l.Item2+12)),ly=Math.Max(6,Math.Min(MapH-34,l.Item3-14));
     frame.Add(new View{Position2D=new Position2D(lx,ly),Size2D=new Size2D(lw,28),BackgroundColor=new Color(0.08f,0.08f,0.1f,.82f),CornerRadius=new Vector4(14,14,14,14)});
     frame.Add(Lbl(l.Item1,lx,ly,lw,28,15,Color.White,HorizontalAlignment.Center));}
    if(m.Map.Summary!=""){
     frame.Add(new View{Position2D=new Position2D(14,14),Size2D=new Size2D(190,74),BackgroundColor=new Color(0.08f,0.08f,0.1f,.88f),CornerRadius=new Vector4(16,16,16,16)});
     frame.Add(Lbl(m.Map.Summary,14,18,190,38,32,Color.White,HorizontalAlignment.Center));
     frame.Add(Lbl(m.Map.Times,14,56,190,26,18,new Color(1,1,1,.7f),HorizontalAlignment.Center));}
    frame.Add(Lbl("Esri, HERE, Garmin · © OpenStreetMap",w-310,MapH-22,300,18,11,new Color(1,1,1,.45f),HorizontalAlignment.End));
    box.Add(frame);y0=MapH+12;
   }
  }
  if(m.Kind=="rows"||m.Kind=="route"){
   for(int i=0;i<Math.Min(maxRows,m.Rows.Count);i++){var r=m.Rows[i];int y=y0+i*56;
    box.Add(new View{Position2D=new Position2D(0,y),Size2D=new Size2D(w,48),BackgroundColor=faint,CornerRadius=new Vector4(14,14,14,14)});
    int x0=16;
    if(r.Image!=""){box.Add(new ImageView{ResourceUrl=r.Image,Position2D=new Position2D(10,y+6),Size2D=new Size2D(36,36),FittingMode=FittingModeType.ShrinkToFit});x0=58;}
    else if(r.Badge!=""){Color bg;try{bg=new Color("#"+(r.BadgeColor!=""?r.BadgeColor:"7C5CFF"));}catch{bg=new Color("#7C5CFF");}
     int bw=Math.Max(44,Math.Min(110,14+r.Badge.Length*12));
     box.Add(new View{Position2D=new Position2D(10,y+8),Size2D=new Size2D(bw,32),BackgroundColor=bg,CornerRadius=new Vector4(16,16,16,16)});
     Color fg=Color.White;if(r.BadgeText!="")try{fg=new Color("#"+r.BadgeText);}catch{}
     box.Add(Lbl(r.Badge,10,y+8,bw,32,r.Badge.Length>4?14:17,fg,HorizontalAlignment.Center));x0=bw+22;}
    int rw=r.Right!=""?Math.Min(230,20+r.Right.Length*11):0;
    if(r.Sub!=""){box.Add(Lbl(r.Title,x0,y+2,w-x0-rw-12,26,19,Color.White));box.Add(Lbl(r.Sub,x0,y+26,w-x0-rw-12,20,14,dim));}
    else box.Add(Lbl(r.Title,x0,y,w-x0-rw-12,48,20,Color.White));
    if(rw>0)box.Add(Lbl(r.Right,w-rw-12,y,rw,48,17,dim,HorizontalAlignment.End));}
   return true;
  }
  if(m.Kind=="screen"){
   // all posters on a strip, 5 visible at a time; the ring marks the one picked with ◀ ▶
   int n=m.Films.Count,vis=Math.Min(5,n),cw=w/5,pw=Math.Min(m.Recipes?180:140,cw-14),ph=pw*3/2,top=6;
   box.ClippingMode=ClippingModeType.ClipChildren;
   int x0=n<5?(w-cw*n)/2:0;
   var strip=new View{Position2D=new Position2D(0,0),Size2D=new Size2D(cw*n+x0,box.Size2D.Height)};
   var inner=new View{Position2D=new Position2D(x0,0),Size2D=new Size2D(cw*n,box.Size2D.Height)};strip.Add(inner);
   for(int i=0;i<n;i++){var f=m.Films[i];int x=i*cw+(cw-pw)/2;
    inner.Add(PosterView(f,x,top,pw,ph));
    int tx=i*cw+4,tw=cw-8;
    inner.Add(Lbl(f.Title+(f.Year!=""?" ("+f.Year+")":""),tx,top+ph+6,tw,26,16,Color.White,HorizontalAlignment.Center));
    inner.Add(Lbl(f.Genre,tx,top+ph+32,tw,22,15,new Color("#F5C518"),HorizontalAlignment.Center));
    inner.Add(Lbl(f.Where,tx,top+ph+54,tw,22,14,dim,HorizontalAlignment.Center));}
   var ring=new View{Position2D=new Position2D(cw/2-(pw+10)/2,top-5),Size2D=new Size2D(pw+10,ph+10),BackgroundColor=new Color(0,0,0,0),
    CornerRadius=new Vector4(15,15,15,15),BorderlineWidth=3,BorderlineColor=new Color("#FFFFFF")};
   inner.Add(ring);
   box.Add(strip);
   m.Strip=strip;m.Ring=ring;m.Cw=cw;m.Visible=vis;
   m.Sel=Math.Max(0,Math.Min(n-1,m.Sel));m.First=Math.Max(0,Math.Min(m.Sel,n-vis));
   strip.PositionX=-m.First*cw;ring.PositionX=m.Sel*cw+cw/2-(pw+10)/2;
   // more to the right
   if(n>5)box.Add(Lbl("›",w-24,top+ph/2-30,24,60,40,new Color(1,1,1,.8f),HorizontalAlignment.Center));
   return true;
  }
  if(m.Kind=="wiki"){
   int x0=0;
   if(m.Image!=""){var frame=new View{Size2D=new Size2D(170,226),BackgroundColor=faint,CornerRadius=new Vector4(14,14,14,14),ClippingMode=ClippingModeType.ClipChildren};
    frame.Add(new ImageView{ResourceUrl=m.Image,Size2D=new Size2D(170,226),FittingMode=FittingModeType.ScaleToFill,CornerRadius=new Vector4(14,14,14,14)});box.Add(frame);x0=190;}
   box.Add(Lbl(m.Title,x0,10,w-x0,40,28,Color.White));
   box.Add(new TextLabel{Text=m.Sub,Position2D=new Position2D(x0,56),Size2D=new Size2D(w-x0,90),PixelSize=19,TextColor=dim,MultiLine=true,LineWrapMode=LineWrapMode.Word,Ellipsis=true});
   box.Add(Lbl("Wikipédia",x0,190,w-x0,30,16,new Color(1,1,1,.4f)));
   return true;
  }
  return false;
 }

 // ---- journeys by public transport (Transitous: open journey planner fed by Île-de-France Mobilités, no account) ----
 // "combien de temps de Bel-Air à la gare Montparnasse", "comment aller à Châtelet": without a start, from home
 // (Home Assistant's zone.home, rounded to about 100 m before it leaves the TV).
 static readonly Regex askRoute=new Regex(@"\b(combien de temps|temps de trajet|itin[ée]raire|trajet|comment (?:aller|je vais|on va|rejoindre|me rendre|se rendre|y aller)|je mets combien|on met combien|il faut combien)\b",I);
 static readonly Regex routeHome=new Regex(@"^(la )?maison$|^chez (moi|nous)$|^ici$|^(mon |le )?domicile$",I);
 static string PlaceName(string p){
  p=Regex.Replace(p.Trim().TrimEnd('?','.','!',' '),@"\s+(en|par le|avec le)\s+(m[ée]tro|transports?( en commun)?|rer|bus|tram|train)\b.*$","",I);
  p=Regex.Replace(p,@"\s+(maintenant|tout de suite|ce soir|demain)$","",I);
  return Regex.Replace(p,@"^(la |le |les |l['’]\s*)","",I).Trim();
 }
 static readonly Regex onFoot=new Regex(@"\s*\b([àa] pied|en marchant|en marche)\b",I);
 // Whisper often hears "la gare" as "la guerre"; "à pied" is a way to go, not a place
 // "la météo à Chessy dans le Loiret": the town is looked for in that department, by sound (Whisper heard Chessy for
 // Chécy). geo.api.gouv.fr gives the department and its towns with their centres.
 static bool TownInDepartment(string town,string dept,out double lat,out double lon,out string name){
  lat=lon=0;name=town;
  try{using(var c=WebClient(8)){
   string dj=c.GetStringAsync("https://geo.api.gouv.fr/departements?fields=nom,code").GetAwaiter().GetResult();
   // departments that sound alike ("Loiré": Loire and Loiret) are all searched; the town decides
   string kd=Phon(dept);var deps=new List<Tuple<int,string>>();
   using(var d=JsonDocument.Parse(dj))foreach(var x in d.RootElement.EnumerateArray())deps.Add(Tuple.Create(Lev(kd,Phon(Str(x,"nom"))),Str(x,"code")));
   int bd=deps.Count>0?deps.Min(x=>x.Item1):99;if(bd>Math.Max(1,kd.Length/4))return false;
   string k=Phon(town);int bt=99;
   foreach(var dep in deps.Where(x=>x.Item1==bd).Take(3)){
    string cj=c.GetStringAsync("https://geo.api.gouv.fr/departements/"+dep.Item2+"/communes?fields=nom,centre").GetAwaiter().GetResult();
    using(var d=JsonDocument.Parse(cj))foreach(var x in d.RootElement.EnumerateArray()){int dd=Lev(k,Phon(Str(x,"nom")));
     if(dd<bt&&x.TryGetProperty("centre",out var ce)){bt=dd;var co=ce.GetProperty("coordinates");lon=co[0].GetDouble();lat=co[1].GetDouble();name=Str(x,"nom");}}}
   Tlog("weather town "+town+" in "+dept+" → "+name+" d="+bt);
   return bt<=Math.Max(1,k.Length/4);
  }}catch(Exception x){Tlog("weather town "+x.GetType().Name);return false;}
 }
 static bool FarTown(HttpClient c,string place,out double lat,out double lon,out string name){
  lat=lon=0;name=place;
  try{
   string js=c.GetStringAsync("https://geo.api.gouv.fr/communes?fields=nom,code,centre,population&boost=population&limit=5&nom="+Uri.EscapeDataString(place)).GetAwaiter().GetResult();
   string k=Phon(place);
   using(var d=JsonDocument.Parse(js))foreach(var x in d.RootElement.EnumerateArray()){
    string code=Str(x,"code");if(Regex.IsMatch(code,"^(75|77|78|91|92|93|94|95)"))continue;
    int pop=x.TryGetProperty("population",out var pp)&&pp.ValueKind==JsonValueKind.Number?pp.GetInt32():0;
    if(pop<30000||Phon(Str(x,"nom"))!=k||!x.TryGetProperty("centre",out var ce))continue;
    var co=ce.GetProperty("coordinates");lon=co[0].GetDouble();lat=co[1].GetDouble();name=Str(x,"nom");Tlog("route far town "+place+" → "+name);return true;}
  }catch(Exception x){Tlog("route far town "+x.GetType().Name);}
  return false;
 }
 static string RouteText(string q){q=Regex.Replace(q,@"\b(la |[àa] la )(guerre|gars|garre)\b","$1gare",I);return onFoot.Replace(q,"");}
 static bool RoutePlaces(string q,out string from,out string to){
  from="";to="";
  q=RouteText(q);
  var t=askRoute.Match(q);if(!t.Success)return false;
  string rest=q.Substring(t.Index+t.Length).Trim().TrimEnd('?','.','!',' ');
  // "combien de temps dure le film" is no journey: a destination word must follow
  if(!t.Value.StartsWith("comment",StringComparison.OrdinalIgnoreCase)&&!Regex.IsMatch(t.Value,"itin|trajet",I)&&
   !Regex.IsMatch(rest,@"^((il faut|faut-il|faut il|ça prend|ca prend|je mets|on met|en (m[ée]tro|transports?( en commun)?|rer))\s+)*(pour|[àa]u?x?|jusqu|vers|de|depuis|d['’])\b",I))return false;
  for(int i=0;i<3;i++)rest=Regex.Replace(rest,@"^(il faut|faut-il|faut il|ça prend|ca prend|je mets|on met|en (m[ée]tro|transports?( en commun)?|rer)|pour (aller|partir|se rendre|me rendre|rejoindre|y aller)|pour|aller|partir|me rendre|se rendre|rejoindre)\b\s*","",I);
  var m=Regex.Match(rest,@"^(?:de|depuis|du|des|d['’])\s*(?<from>.+?)\s+(?:jusqu['’ ]?(?:[àa]u?x?|au)|[àa]|au|aux|vers|pour aller [àa]u?|pour|et)\s+(?<to>.+)$",I);
  if(m.Success){from=PlaceName(m.Groups["from"].Value);to=PlaceName(m.Groups["to"].Value);}
  else{
   m=Regex.Match(rest,@"^(?:jusqu['’ ]?(?:[àa]u?x?|au)|[àa]u?x?|vers|pour)?\s*(?<to>.+?)(?:\s+(?:depuis|en partant de)\s+(?<from>.+))?$",I);
   if(!m.Success)return false;to=PlaceName(m.Groups["to"].Value);from=m.Groups["from"].Success?PlaceName(m.Groups["from"].Value):"";
  }
  if(routeHome.IsMatch(from))from="";
  if(Regex.IsMatch(q,@"\bpourquoi\b",I)||Regex.IsMatch(Fold(to),@"^((de|du|d|en|un|une|le|la) )?(metro|rer|bus|tram|train|transports?|trajet|ca|la|ici|quoi)$"))return false;
  return to.Length>=2&&!routeHome.IsMatch(to);
 }
 // A street "à" a town is searched as "street, town"; a name Whisper misheard ("rue Charloré à Pontin") that finds
 // nothing near Paris is corrected by Qwen, then searched again (the search itself forgives small slips).
 static string TownSplit(string text){return Regex.Replace(text.Trim(),@"\s+(?:[àa]|au)\s+(?=[^\s,]+(?:[\s-][^\s,]+){0,3}$)",", ",I);}
 static bool Geocode(HttpClient c,string text,out double lat,out double lon,out string name){
  string t=TownSplit(text);
  var halves=t.Split(new[]{','},2);string place=halves[0].Trim(),townHeard=halves.Length>1?halves[1].Trim():"";
  string[] town=townHeard!=""?MatchTown(c,townHeard):null;
  if(town!=null)Tlog("route town "+townHeard+" → "+town[0]);
  bool street=Regex.IsMatch(place,@"\b(rue|avenue|boulevard|bd|quai|all[ée]e|impasse|chemin|place|square|cours|villa|passage|sentier)\b",I);
  if(street&&BanStreet(c,place,town,out lat,out lon,out name))return true;
  // a big town further away ("Orléans", "Lille"): French towns of 30,000 people or more, by sound
  if(!street&&town==null&&FarTown(c,place,out lat,out lon,out name))return true;
  // "la gare de Vincennes": the station named after the town
  var gm=Regex.Match(place,@"^(?:la\s+)?gare\s+(?:de\s+|d['’]\s*|du\s+)?(.+)$",I);
  if(gm.Success&&town==null){var gt=MatchTown(c,gm.Groups[1].Value);if(gt!=null&&GeocodeOnce(c,gt[0],out lat,out lon,out name))return true;}
  if(GeocodeOnce(c,town!=null?place+", "+town[0]:t,out lat,out lon,out name))return true;
  if(!macUp)return false;
  string fixedName=OllamaChat(new[]{new[]{"system","Tu corriges un lieu d’Île-de-France mal transcrit par la reconnaissance vocale (rues, communes, gares, stations, monuments). Le nom de la rue et celui de la commune peuvent être déformés tous les deux. Réponds uniquement le lieu corrigé, sous la forme « rue, commune » ou « nom du lieu », sans phrase."},new[]{"user",text}},false,30);
  fixedName=(fixedName??"").Trim().Trim('«','»','"','.',' ');
  Tlog("route place "+text+" → "+fixedName);
  if(fixedName==""||fixedName.Length>80||string.Equals(fixedName,t,StringComparison.OrdinalIgnoreCase))return false;
  string f2=TownSplit(fixedName);var fh=f2.Split(new[]{','},2);
  if(Regex.IsMatch(fh[0],@"\b(rue|avenue|boulevard|bd|quai|all[ée]e|impasse|chemin|place|square|cours|villa|passage)\b",I)&&BanStreet(c,fh[0].Trim(),fh.Length>1?MatchTown(c,fh[1].Trim()):null,out lat,out lon,out name))return true;
  return GeocodeOnce(c,f2,out lat,out lon,out name);
 }
 // How a name sounds in French, roughly: "Charloré" and "Charles Auray" both give "charlor", "Pontin" and "Pantin" "pantin".
 static string Phon(string t){
  var sb=new StringBuilder();
  foreach(var w0 in Fold(t).Split(' ')){
   if(w0==""||placeStop.Contains(w0)||w0=="sur"||w0=="sous"||w0=="en")continue;
   string w=Regex.Replace(w0,"(ay|ai|et|er|ez)$","e"),w2=Regex.Replace(w,"(es|e|s|t|d|x)$","");if(w2!="")w=w2;
   w=w.Replace("eau","o").Replace("au","o").Replace("ph","f").Replace("qu","k").Replace("y","i");
   w=Regex.Replace(w,"c(?=[aou])","k");w=Regex.Replace(w,"c(?=[eiy])","s");w=Regex.Replace(w,@"(.)\1","$1");sb.Append(w);}
  return Regex.Replace(sb.ToString(),"[aeo]n(?![aeiou])","an");
 }
 // Île-de-France towns (geo.api.gouv.fr, fetched once and kept): the heard town is the one that sounds closest.
 static List<string[]> idfTowns;
 static string[] MatchTown(HttpClient c,string heard){
  try{
   if(idfTowns==null){
    string f=System.IO.Path.Combine(SharedDir("route"),"..","communes-idf.json");f=System.IO.Path.GetFullPath(f);
    string js=File.Exists(f)?File.ReadAllText(f):null;
    if(js==null){js=c.GetStringAsync("https://geo.api.gouv.fr/communes?codeRegion=11&fields=nom,code&format=json").GetAwaiter().GetResult();File.WriteAllText(f,js);}
    using(var d=JsonDocument.Parse(js))idfTowns=d.RootElement.EnumerateArray().Select(x=>new[]{Str(x,"nom"),Str(x,"code"),Phon(Str(x,"nom")),Phon(Regex.Split(Str(x,"nom"),"[- ]")[0])}).ToList();
   }
   string k=Phon(heard);if(k.Length<3)return null;
   string[] best=null;int bd=99;
   foreach(var t in idfTowns){int dd=Lev(k,t[2]);if(t[3].Length>=5&&!t[3].StartsWith("sain"))dd=Math.Min(dd,Lev(k,t[3]));if(dd<bd||dd==bd&&t[1].StartsWith("75")){bd=dd;best=t;}}
   // short names must sound the same ("Lyon" is not "Diant"); longer ones may differ by a sound or two
   return bd<=(k.Length<=5?0:k.Length<=9?1:2)?best:null;
  }catch(Exception x){Tlog("route towns "+x.GetType().Name);return null;}
 }
 // Streets through the national address base (api-adresse.data.gouv.fr), which forgives spelling; the street that
 // sounds closest to what was heard wins, in the heard town when there is one, else anywhere in Île-de-France.
 static bool BanStreet(HttpClient c,string street,string[] town,out double lat,out double lon,out string name){
  lat=lon=0;name=street;
  try{
   LoadCenter();var inv=CultureInfo.InvariantCulture;
   string url="https://api-adresse.data.gouv.fr/search/?limit=15&q="+Uri.EscapeDataString(street+(town!=null?" "+town[0]:""))+"&lat="+ctrLat.ToString("0.00",inv)+"&lon="+ctrLon.ToString("0.00",inv)+(town!=null?"&citycode="+town[1]:"");
   string js=c.GetStringAsync(url).GetAwaiter().GetResult();string k=Phon(street);if(k.Length<3)return false;
   int bd=99;double bm=0;
   using(var d=JsonDocument.Parse(js))foreach(var f in d.RootElement.GetProperty("features").EnumerateArray()){
    var p=f.GetProperty("properties");string pc=Str(p,"postcode");
    if(!(pc.StartsWith("75")||pc.StartsWith("77")||pc.StartsWith("78")||pc.StartsWith("91")||pc.StartsWith("92")||pc.StartsWith("93")||pc.StartsWith("94")||pc.StartsWith("95")))continue;
    string sname=Str(p,"street");if(sname=="")sname=Str(p,"name");
    int dd=Lev(k,Phon(sname));var co=f.GetProperty("geometry").GetProperty("coordinates");double flo=co[0].GetDouble(),fla=co[1].GetDouble(),fm=Meters(fla,flo)+(town==null&&!pc.StartsWith("75")?50000:0); // no town said: Paris first
    // the street that sounds closest; among same-sounding streets (many "place de la République"), the nearest
    if(dd<bd||dd==bd&&fm<bm){bd=dd;bm=fm;lon=flo;lat=fla;name=sname+", "+Str(p,"city");}}
   Tlog("route street "+street+" → "+name+" d="+bd);
   return bd<=Math.Max(2,k.Length/3);
  }catch(Exception x){Tlog("route street "+x.GetType().Name);return false;}
 }
 static bool GeocodeOnce(HttpClient c,string text,out double lat,out double lon,out string name){
  lat=lon=0;name=text;LoadCenter();
  string js=c.GetStringAsync("https://api.transitous.org/api/v1/geocode?language=fr&place="+ctrLat.ToString("0.00",CultureInfo.InvariantCulture)+","+ctrLon.ToString("0.00",CultureInfo.InvariantCulture)+"&text="+Uri.EscapeDataString(text)).GetAwaiter().GetResult();
  // what was asked, split into the place's own words and the town (after a comma)
  var halves=text.Split(new[]{','},2);
  string[] own=PlaceWords(halves[0]),town=halves.Length>1?PlaceWords(halves[1]):new string[0];
  bool street=Regex.IsMatch(halves[0],@"\b(rue|avenue|boulevard|bd|quai|all[ée]e|impasse|chemin|place|square|cours|villa|passage)\b",I);
  double best=-1;
  int rank=-1;string said=Phon(halves[0]);
  using(var d=JsonDocument.Parse(js))foreach(var x in d.RootElement.EnumerateArray().Take(6)){
   rank++;
   double la=x.GetProperty("lat").GetDouble(),lo=x.GetProperty("lon").GetDouble();
   string rname=Str(x,"name");var nameW=PlaceWords(rname);
   var areaW=x.TryGetProperty("areas",out var ar)?ar.EnumerateArray().SelectMany(a=>PlaceWords(Str(a,"name"))).ToArray():new string[0];
   // a town is a place named like its own area ("Montrouge" in Montrouge): it beats a café or a stop of that name
   bool exact=Phon(rname)==said,townLike=exact&&Str(x,"type")=="PLACE"&&x.TryGetProperty("areas",out var ar2)&&ar2.EnumerateArray().Any(a=>Phon(Str(a,"name"))==said);
   if(Meters(la,lo)>80000)continue;
   // the search forgives slips but may land on another street: the result must look like what was said
   int found=own.Count(w=>nameW.Any(n=>Close(w,n)));
   bool sounds=own.Length>0&&Lev(Phon(halves[0]),Phon(rname))<=Math.Max(1,Phon(halves[0]).Length/4);
   if(own.Length>0&&found*2<own.Length&&!sounds)continue;
   if(town.Length>0&&!town.All(w=>areaW.Concat(nameW).Any(n=>Close(w,n))))continue;
   // the closest to what was said wins; a street asked for is an address, not a hotel or a shop with that name
   double score=found+(street&&Str(x,"type")=="ADDRESS"?0.5:0)-(street&&Str(x,"type")=="PLACE"?0.5:0)-Math.Min(Meters(la,lo),80000)/200000+(exact?1:0)+(townLike?1:0)-rank*0.05; // the very name first, then the search's order and the nearest
   if(score>best){best=score;lat=la;lon=lo;name=rname;}}
  return best>=0;
 }
 static readonly HashSet<string> placeStop=new HashSet<string>{"rue","avenue","av","boulevard","bd","place","de","du","des","la","le","les","l","d","quai","allee","impasse","chemin","route","square","cours","villa","passage","sentier","et"};
 static string[] PlaceWords(string t){return Fold(t).Split(' ').Where(w=>w.Length>1&&!placeStop.Contains(w)).ToArray();}
 static bool Close(string a,string b){if(a==b||a.Length>=4&&b.StartsWith(a)||b.Length>=4&&a.StartsWith(b))return true;int m=Math.Max(a.Length,b.Length);return m>=4&&Lev(a,b)<=Math.Max(1,m/3);}
 static string LegName(JsonElement l){
  string mode=Str(l,"mode"),sn=Str(l,"routeShortName");
  return mode=="SUBWAY"?"métro "+sn:mode=="BUS"||mode=="COACH"?"bus "+sn:mode=="TRAM"?"tram "+sn.Replace("T",""):
   (mode.Contains("RAIL")||mode=="SUBURBAN")?(Regex.IsMatch(sn,@"^[A-E]$")?"RER "+sn:"train "+sn):Str(l,"displayName");
 }
 static DateTime Local(string iso){return DateTime.Parse(iso,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind).ToLocalTime();}
 const int MapW=772,MapH=300;
 static List<double[]> Polyline(string s,int prec){
  var pts=new List<double[]>();double f=Math.Pow(10,prec);int i=0;long lat=0,lon=0;
  while(i<s.Length){for(int k=0;k<2;k++){long res=0;int sh=0,b;do{b=s[i++]-63;res|=(long)(b&0x1f)<<sh;sh+=5;}while(b>=0x20&&i<s.Length);long d=(res&1)!=0?~(res>>1):(res>>1);if(k==0)lat+=d;else lon+=d;}pts.Add(new[]{lat/f,lon/f});}
  return pts;
 }
 static double MercX(double lon,int z){return (lon+180)/360*256*(1<<z);}
 static double MercY(double lat,int z){double r=lat*Math.PI/180;return (1-Math.Log(Math.Tan(r)+1/Math.Cos(r))/Math.PI)/2*256*(1<<z);}
 // The best journey on a dark map (Esri's dark grey canvas, base and labels, no account): each line in its own colour over a dark outline,
 // walks dotted, stops as small dots, changes and both ends as rings with their names.
 static RouteMap DrawRoute(HttpClient c,JsonElement it){
  var legs=it.GetProperty("legs").EnumerateArray().ToList();
  var segs=new List<Tuple<string,bool,List<double[]>>>();var stops=new List<double[]>();var marks=new List<Tuple<string,double,double,string>>();
  foreach(var l in legs){
   var g=l.GetProperty("legGeometry");var pts=Polyline(Str(g,"points"),g.TryGetProperty("precision",out var pr)?pr.GetInt32():6);if(pts.Count<2)continue;
   bool walk=Str(l,"mode")=="WALK";string col=walk?"ffffff":Str(l,"routeColor");if(col=="")col="7C5CFF";
   segs.Add(Tuple.Create(col,walk,pts));
   if(!walk){
    if(l.TryGetProperty("intermediateStops",out var st))foreach(var x in st.EnumerateArray())stops.Add(new[]{x.GetProperty("lat").GetDouble(),x.GetProperty("lon").GetDouble()});
    var f=l.GetProperty("from");var t=l.GetProperty("to");
    if(!marks.Any(mk=>mk.Item1==Str(f,"name")))marks.Add(Tuple.Create(Str(f,"name"),f.GetProperty("lat").GetDouble(),f.GetProperty("lon").GetDouble(),col));
    marks.RemoveAll(mk=>mk.Item1==Str(t,"name"));marks.Add(Tuple.Create(Str(t,"name"),t.GetProperty("lat").GetDouble(),t.GetProperty("lon").GetDouble(),col));
   }
  }
  if(segs.Count==0)return null;
  if(marks.Count==0){var f0=legs[0].GetProperty("from");var t0=legs[legs.Count-1].GetProperty("to");
   marks.Add(Tuple.Create(Str(f0,"name"),f0.GetProperty("lat").GetDouble(),f0.GetProperty("lon").GetDouble(),"9A9AA8"));
   marks.Add(Tuple.Create(Str(t0,"name"),t0.GetProperty("lat").GetDouble(),t0.GetProperty("lon").GetDouble(),"9A9AA8"));}
  var all=segs.SelectMany(x=>x.Item3).ToList();
  double minLa=all.Min(p=>p[0]),maxLa=all.Max(p=>p[0]),minLo=all.Min(p=>p[1]),maxLo=all.Max(p=>p[1]);
  int z=16;while(z>9&&(MercX(maxLo,z)-MercX(minLo,z)>MapW-200||MercY(minLa,z)-MercY(maxLa,z)>MapH-90))z--;
  double cx=(MercX(minLo,z)+MercX(maxLo,z))/2,cy=(MercY(minLa,z)+MercY(maxLa,z))/2,left=cx-MapW/2.0,top=cy-MapH/2.0;
  Func<double,double,string> P=(la,lo)=>(MercX(lo,z)-left).ToString("0.#",CultureInfo.InvariantCulture)+","+(MercY(la,z)-top).ToString("0.#",CultureInfo.InvariantCulture);
  var map=new RouteMap();
  // tiles, fetched together (kept in a small cache)
  var jobs=new List<Task<Tuple<string,int,int>>>();
  for(int tx=(int)Math.Floor(left/256);tx<=(int)Math.Floor((left+MapW)/256);tx++)for(int ty=(int)Math.Floor(top/256);ty<=(int)Math.Floor((top+MapH)/256);ty++){
   int X=tx,Y=ty;
   foreach(var layer in new[]{"World_Dark_Gray_Base","World_Dark_Gray_Reference"}){string url="https://server.arcgisonline.com/ArcGIS/rest/services/Canvas/"+layer+"/MapServer/tile/"+z+"/"+Y+"/"+X;
    jobs.Add(Task.Run(()=>Tuple.Create(CacheImage(c,url,"tiles"),(int)Math.Round(X*256-left),(int)Math.Round(Y*256-top))));}}
  Task.WaitAll(jobs.ToArray(),6000);
  foreach(var j in jobs)if(j.IsCompleted&&j.Result.Item1!="")map.Tiles.Add(j.Result);
  try{PruneDir(SharedDir("tiles"),new HashSet<string>(map.Tiles.Select(t=>System.IO.Path.GetFileName(t.Item1))),600);}catch{}
  var svg=new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='"+MapW+"' height='"+MapH+"' viewBox='0 0 "+MapW+" "+MapH+"'>");
  svg.Append("<rect width='"+MapW+"' height='"+MapH+"' fill='#000' fill-opacity='0.18'/>");
  foreach(var sg in segs){string pts=string.Join(" ",sg.Item3.Select(p=>P(p[0],p[1])));
   if(sg.Item2)svg.Append("<polyline points='"+pts+"' fill='none' stroke='#fff' stroke-opacity='0.85' stroke-width='4' stroke-linecap='round' stroke-dasharray='1,8'/>");
   else svg.Append("<polyline points='"+pts+"' fill='none' stroke='#000' stroke-opacity='0.55' stroke-width='13' stroke-linecap='round' stroke-linejoin='round'/><polyline points='"+pts+"' fill='none' stroke='#"+sg.Item1+"' stroke-width='8' stroke-linecap='round' stroke-linejoin='round'/>");}
  foreach(var st in stops){var xy=P(st[0],st[1]).Split(',');svg.Append("<circle cx='"+xy[0]+"' cy='"+xy[1]+"' r='3.2' fill='#fff'/>");}
  for(int i=0;i<marks.Count;i++){var mk=marks[i];var xy=P(mk.Item2,mk.Item3).Split(',');bool end=i==marks.Count-1,start=i==0;
   svg.Append("<circle cx='"+xy[0]+"' cy='"+xy[1]+"' r='"+(start||end?11:8)+"' fill='"+(end?"#"+mk.Item4:"#fff")+"' stroke='"+(end?"#fff":"#"+mk.Item4)+"' stroke-width='4'/>");
   map.Labels.Add(Tuple.Create(mk.Item1,(int)double.Parse(xy[0],CultureInfo.InvariantCulture),(int)double.Parse(xy[1],CultureInfo.InvariantCulture)));}
  svg.Append("</svg>");
  string dir=SharedDir("route"),body=svg.ToString(),file=System.IO.Path.Combine(dir,Hash(body)+".svg");
  if(!File.Exists(file))File.WriteAllText(file,body);
  try{PruneDir(dir,new HashSet<string>{System.IO.Path.GetFileName(file)},20);}catch{}
  map.Svg=file;
  return map;
 }
 static string ToolRoute(string q){
  if(!RoutePlaces(q,out string from,out string to))return null;
  using(var c=WebClient(10)){
   c.DefaultRequestHeaders.UserAgent.Clear();c.DefaultRequestHeaders.UserAgent.ParseAdd("BelAirOS-TV/1.0");
   double fla,flo,tla,tlo;string fname,tname;
   // From home: Bel-Air is the station, reached on foot (the distance is worked out here; home never leaves the TV).
   int walkHome=0;
   if(from==""){LoadCenter();fla=belAirLat;flo=belAirLon;fname="la maison";if(ctrLoaded&&!demoCenter){double dm=Meters(belAirLat,belAirLon);if(dm<2000)walkHome=(int)Math.Ceiling(dm*1.3/75);}}
   else if(!Geocode(c,from,out fla,out flo,out fname))return "Je ne trouve pas « "+from+" ».";
   if(!Geocode(c,to,out tla,out tlo,out tname))return "Je ne trouve pas « "+to+" ».";
   var inv=CultureInfo.InvariantCulture;
   string at=DateTime.UtcNow.AddMinutes(walkHome).ToString("yyyy-MM-ddTHH:mm:ssZ",inv);
   if(onFoot.IsMatch(q)){
    string wj=c.GetStringAsync("https://api.transitous.org/api/v5/plan?directModes=WALK&maxDirectTime=14400&time="+at+"&fromPlace="+fla.ToString("0.#####",inv)+","+flo.ToString("0.#####",inv)+"&toPlace="+tla.ToString("0.#####",inv)+","+tlo.ToString("0.#####",inv)).GetAwaiter().GetResult();
    using(var wd=JsonDocument.Parse(wj)){
     assistBy="itinéraire";
     var dirw=wd.RootElement.TryGetProperty("direct",out var dw)?dw.EnumerateArray().FirstOrDefault(x=>Str(x.GetProperty("legs")[0],"mode")=="WALK"):default;
     if(dirw.ValueKind!=JsonValueKind.Object)return "Je ne trouve pas de chemin à pied jusqu’à "+tname+".";
     int wm=dirw.GetProperty("duration").GetInt32()/60+walkHome;double km=dirw.GetProperty("legs").EnumerateArray().Sum(l=>l.TryGetProperty("distance",out var ds)&&ds.ValueKind==JsonValueKind.Number?ds.GetDouble():0)/1000+walkHome*0.075;
     var arrW=DateTime.Now.AddMinutes(wm);
     RouteMap wmap=null;try{wmap=DrawRoute(c,dirw);}catch(Exception x){Tlog("route map "+x.GetType().Name+" "+x.Message);}
     string dur=wm>=60?(wm/60)+" h "+(wm%60).ToString("00"):wm+" min";
     if(wmap!=null){wmap.Summary=dur;wmap.Times=DateTime.Now.ToString("HH:mm")+" → "+arrW.ToString("HH:mm");}
     assistModule=new AssistModule{Kind="route",Title=tname,Map=wmap,Rows=new List<RowItem>{new RowItem{Badge="à pied",BadgeColor="4A4A55",Title="Jusqu’à "+tname,Sub="depuis "+fname+" · "+km.ToString("0.0",CultureInfo.GetCultureInfo("fr-FR"))+" km",Right=dur}}};
     return tname+" à pied depuis "+fname+" : "+dur+" ("+km.ToString("0.0",CultureInfo.GetCultureInfo("fr-FR"))+" km). Arrivée vers "+arrW.ToString("HH:mm")+".";
    }
   }
   string js=c.GetStringAsync("https://api.transitous.org/api/v5/plan?numItineraries=4&time="+at+"&fromPlace="+fla.ToString("0.#####",inv)+","+flo.ToString("0.#####",inv)+"&toPlace="+tla.ToString("0.#####",inv)+","+tlo.ToString("0.#####",inv)).GetAwaiter().GetResult();
   using(var d=JsonDocument.Parse(js)){
    var root=d.RootElement;int walk=-1;
    if(root.TryGetProperty("direct",out var dir))foreach(var x in dir.EnumerateArray())if(Str(x.GetProperty("legs")[0],"mode")=="WALK"){int m=x.GetProperty("duration").GetInt32()/60;if(walk<0||m<walk)walk=m;}
    var its=root.GetProperty("itineraries").EnumerateArray().Where(x=>x.GetProperty("legs").EnumerateArray().Any(l=>Str(l,"mode")!="WALK"))
     .OrderBy(x=>Local(Str(x,"endTime"))).Take(3).ToList();
    assistBy="itinéraire";
    if(its.Count==0)return walk>0?tname+" depuis "+fname+" : "+walk+" min à pied.":"Je ne trouve pas de trajet en transports jusqu’à "+tname+".";
    var rows=new List<RowItem>();string answer=null;
    // every section of the best journey: walks, each line with its direction, stops and times
    {var legs=its[0].GetProperty("legs").EnumerateArray().ToList();
     for(int i=0;i<legs.Count;i++){var l=legs[i];int lm=(int)Math.Round(l.GetProperty("duration").GetInt32()/60.0);string to2=Str(l.GetProperty("to"),"name");
      if(Str(l,"mode")=="WALK"){
       if(i==0&&walkHome>0){rows.Add(new RowItem{Badge="à pied",BadgeColor="4A4A55",Title="Jusqu’à "+(lm>3?to2:"Bel-Air"),Sub="depuis la maison",Right=(walkHome+lm)+" min"});continue;}
       if(lm<1)continue;
       bool lastLeg=i==legs.Count-1;
       rows.Add(new RowItem{Badge="à pied",BadgeColor="4A4A55",Title=lastLeg?"Jusqu’à "+tname:i==0?"Jusqu’à "+to2:"Correspondance à "+Str(l.GetProperty("from"),"name"),Sub=lastLeg?"depuis "+Str(l.GetProperty("from"),"name"):"",Right=lm+" min"});continue;}
      string sn=Str(l,"routeShortName"),mode=Str(l,"mode");
      string badge=mode=="SUBWAY"?"M"+sn:(mode.Contains("RAIL")||mode=="SUBURBAN")&&Regex.IsMatch(sn,@"^[A-E]$")?"RER "+sn:mode=="BUS"?"Bus "+sn:mode=="TRAM"?sn:sn!=""?sn:LegName(l);
      int nst=l.TryGetProperty("intermediateStops",out var ist)?ist.GetArrayLength()+1:0;
      string head=Str(l,"headsign");
      rows.Add(new RowItem{Badge=badge,BadgeColor=Str(l,"routeColor"),BadgeText=Str(l,"routeTextColor"),Title=Str(l.GetProperty("from"),"name")+" → "+to2,
       Sub=(head!=""?"direction "+head:"")+(nst>0?(head!=""?" · ":"")+nst+(nst>1?" arrêts":" arrêt"):"")+" · "+lm+" min",
       Right=Local(Str(l,"startTime")).ToString("HH:mm")+" → "+Local(Str(l,"endTime")).ToString("HH:mm")});}}
    var later=new List<string>();
    foreach(var it in its){
     var legs=it.GetProperty("legs").EnumerateArray().ToList();var ride=legs.Where(l=>Str(l,"mode")!="WALK").ToList();
     int min=it.GetProperty("duration").GetInt32()/60+walkHome;var dep=Local(Str(it,"startTime")).AddMinutes(-walkHome);var arr=Local(Str(it,"endTime"));
     var board=Local(Str(ride[0],"startTime"));
     var chain=new List<string>{Str(ride[0].GetProperty("from"),"name")};foreach(var l in ride){chain.Add(LegName(l));chain.Add(Str(l.GetProperty("to"),"name"));}
     if(answer!=null)later.Add(dep.ToString("HH:mm")+" ("+string.Join("+",ride.Select(l=>Str(l,"routeShortName")))+", "+min+" min)");
     if(false)rows.Add(new RowItem{Badge=Str(ride[0],"routeShortName"),BadgeColor=Str(ride[0],"routeColor"),Title=min+" min · départ "+dep.ToString("HH:mm")+" → arrivée "+arr.ToString("HH:mm"),Sub=char.ToUpper(LegName(ride[0])[0])+LegName(ride[0]).Substring(1)+" à "+board.ToString("HH:mm")+" · "+string.Join(" › ",chain),Right=""});
     if(answer==null){
      var parts=new List<string>();
      int access=Str(legs[0],"mode")=="WALK"?legs[0].GetProperty("duration").GetInt32()/60:0;
      if(walkHome>0)parts.Add((walkHome+access)+" min à pied jusqu’à "+(access>3&&Str(legs[0],"mode")=="WALK"?Str(legs[0].GetProperty("to"),"name"):"Bel-Air"));
      else if(Str(legs[0],"mode")=="WALK"&&legs[0].GetProperty("duration").GetInt32()>=60)parts.Add(legs[0].GetProperty("duration").GetInt32()/60+" min à pied jusqu’à "+Str(legs[0].GetProperty("to"),"name"));
      foreach(var l in ride)parts.Add(LegName(l)+" jusqu’à "+Str(l.GetProperty("to"),"name")+" ("+l.GetProperty("duration").GetInt32()/60+" min)");
      var last=legs[legs.Count-1];if(Str(last,"mode")=="WALK"&&last.GetProperty("duration").GetInt32()>=60)parts.Add("puis "+last.GetProperty("duration").GetInt32()/60+" min à pied");
      answer=tname+" depuis "+fname+" : "+min+" min. "+char.ToUpper(parts[0][0])+parts[0].Substring(1)+(parts.Count>1?", "+string.Join(", ",parts.Skip(1)):"")+". "+(walkHome>0?"Pars à "+dep.ToString("HH:mm")+" pour le "+LegName(ride[0])+" de "+board.ToString("HH:mm"):"Départ "+board.ToString("HH:mm"))+", arrivée "+arr.ToString("HH:mm")+"."
       +(walk>0&&walk<=min+5?" À pied : "+walk+" min.":"");
     }
    }
    if(later.Count>0){if(rows.Count>=7)rows.RemoveRange(6,rows.Count-6);rows.Add(new RowItem{Badge="+",BadgeColor="3A3A44",Title="Départs suivants",Sub=string.Join(" · ",later)});}
    else if(rows.Count>7)rows.RemoveRange(7,rows.Count-7);
    RouteMap map=null;try{map=DrawRoute(c,its[0]);}catch(Exception x){Tlog("route map "+x.GetType().Name+" "+x.Message);}
    if(map!=null){var b=its[0];map.Summary=(b.GetProperty("duration").GetInt32()/60+walkHome)+" min";map.Times=Local(Str(b,"startTime")).AddMinutes(-walkHome).ToString("HH:mm")+" → "+Local(Str(b,"endTime")).ToString("HH:mm");}
    assistModule=new AssistModule{Kind="route",Title=tname,Rows=rows,Map=map};
    return answer;
   }
  }
 }

 // ---- lights switched straight away when Home Assistant's own assistant does not get the sentence ----
 // "est-ce que tu peux éteindre la lampe orange et la lampe musique", "allume la lote musique" (a Whisper slip):
 // the names are matched word by word, with a little tolerance for misheard words, then the lights are switched
 // with one service call. Before, such sentences went to the model through Home Assistant: 15–25 s.
 const string lightsTpl=@"{% set gm=namespace(m=[]) %}{% for s in states.light %}{% set gm.m=gm.m+(s.attributes.entity_id|default([],true)|list) %}{% endfor %}{% set ns=namespace(l=[]) %}{% for s in states.light if 'segment' not in s.entity_id and s.entity_id not in gm.m and s.state!='unavailable' %}{% set ns.l=ns.l+[[s.entity_id,s.name]] %}{% endfor %}{{ ns.l|tojson }}";
 static readonly HashSet<string> lightGeneric=new HashSet<string>{"la","le","les","l","de","du","des","d","lampe","lampes","lumiere","lumieres","light","lampadaire","ampoule","led","cloud","local","spot","spots"};
 static string Fold(string t){
  var n=t.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);var sb=new StringBuilder();
  foreach(var ch in n)if(CharUnicodeInfo.GetUnicodeCategory(ch)!=UnicodeCategory.NonSpacingMark)sb.Append(char.IsLetterOrDigit(ch)?ch:' ');
  return Regex.Replace(sb.ToString(),@"\s+"," ").Trim();
 }
 static int Lev(string a,string b){
  var d=new int[a.Length+1,b.Length+1];for(int i=0;i<=a.Length;i++)d[i,0]=i;for(int j=0;j<=b.Length;j++)d[0,j]=j;
  for(int i=1;i<=a.Length;i++)for(int j=1;j<=b.Length;j++)d[i,j]=Math.Min(Math.Min(d[i-1,j]+1,d[i,j-1]+1),d[i-1,j-1]+(a[i-1]==b[j-1]?0:1));
  return d[a.Length,b.Length];
 }
 static bool WordLike(string a,string b){if(a==b)return true;int m=Math.Max(a.Length,b.Length);return m>=5&&Lev(a,b)<=(m>=8?2:1);}
 static string FastLights(string text){
  string t=Regex.Replace(text.Trim().TrimEnd('?','.','!',' '),@"^(est-ce que |est ce que )?(tu peux |tu pourrais |peux-tu |pourrais-tu |peux tu |pourrais tu )","",I);
  t=Regex.Replace(t,@"\s*,?\s*s'?il te pla[iî]t$","",I);
  var m=Regex.Match(t,@"^(?<v>allume[rz]?|[ée]tein[st]|[ée]teindre|[ée]teignez)\s+(?<rest>.+)$",I);
  if(!m.Success)return null;
  bool on=m.Groups["v"].Value.StartsWith("allum",StringComparison.OrdinalIgnoreCase);
  var parts=Regex.Split(m.Groups["rest"].Value,@"\s*(?:,|\bet\b)\s*",I).Select(Fold).Where(x=>x!="").ToList();
  if(parts.Count==0||parts.Count>6)return null;
  string js=HaPostJson("/api/template",JsonSerializer.Serialize(new{template=lightsTpl}));if(js==null)return null;
  var lights=new List<Tuple<string,string,string[]>>();
  using(var d=JsonDocument.Parse(js))foreach(var x in d.RootElement.EnumerateArray()){
   string name=Regex.Replace(x[1].GetString()??"",@"\s*·\s*(local|cloud)\b","",I).Trim();
   var words=Fold(name).Split(' ').Where(w=>w!=""&&!lightGeneric.Contains(w)).ToArray();
   if(words.Length>0)lights.Add(Tuple.Create(x[0].GetString(),name,words));}
  var ids=new List<string>();var names=new List<string>();
  foreach(var part in parts){
   var pw=part.Split(' ').Where(w=>w!=""&&!lightGeneric.Contains(w)).ToArray();if(pw.Length==0)return null;
   bool saidKind=Regex.IsMatch(part,@"\b(lampe|lampes|lumiere|lumieres|lampadaire|ampoule|spots?|led)\b");
   // every distinctive word of the light's name was said; one extra word is allowed ("la lote musique", "la lampe orange
   // du salon"); the light that covers most of what was said wins, and a tie between two lights is left to the assistants
   var hits=lights.Where(l=>l.Item3.All(w=>pw.Any(p=>WordLike(p,w)))).Select(l=>new{l,left=pw.Count(p=>!l.Item3.Any(w=>WordLike(p,w)))}).Where(x=>x.left<=1)
    // "éteins la musique" is about the music, not "Lampe Musique": the kind of light, or a word in its place, must be said
    .Where(x=>saidKind||x.left>0||!Regex.IsMatch(Fold(x.l.Item2),@"\b(lampe|lumiere|lampadaire|ampoule|spots?)\b")).ToList();
   if(hits.Count==0)return null;
   int best=hits.Min(x=>x.left);
   var byName=hits.Where(x=>x.left==best).Select(x=>x.l).GroupBy(h=>h.Item2).ToList();if(byName.Count>1)return null;
   ids.AddRange(byName[0].Select(h=>h.Item1));names.Add(byName[0].Key);
  }
  bool ok=HaPost("/api/services/light/"+(on?"turn_on":"turn_off"),JsonSerializer.Serialize(new{entity_id=ids.Distinct().ToArray()}));
  Tlog("assist fast lights "+(on?"on ":"off ")+string.Join(",",ids)+" ok="+ok);
  if(!ok)return null;
  assistBy="maison";
  string who=names.Count==1?names[0]:string.Join(", ",names.Take(names.Count-1))+" et "+names[names.Count-1];
  return who+(names.Count>1?(on?" allumées.":" éteintes."):(on?" allumée.":" éteinte."));
 }

 // ---- films and series: real titles with their IMDb rating and where to watch them in France (JustWatch, no account) ----
 // Qwen only reads the request (a title, "like X", or what kind of suggestion); every title, rating and platform shown
 // comes from JustWatch, so nothing is made up. Suggestions favour the apps on the Apple TV and good ratings.
 sealed class Screen { public string Original="",Title="",Year="",Kind="",Genres="",Poster="",Desc="",Where="",Id=""; public double Score; public int Votes; public bool Mine; public List<string[]> Open=new List<string[]>(); }
 // JustWatch package → the app's name on the Apple TV
 static readonly Dictionary<string,string> atvForPackage=new Dictionary<string,string>{{"nfx","Netflix"},{"nfa","Netflix"},{"prv","Prime Video"},{"dnp","Disney+"},{"cpd","CANAL+"},{"cns","CANAL+"},{"art","ARTE"},{"atp","TV"},{"mlt","Molotov"}};
 static HashSet<string> atvInstalled;
 static HashSet<string> AtvInstalled(){
  if(atvInstalled!=null)return atvInstalled;
  try{string f=System.IO.Path.Combine(SharedDir("config"),"atv-apps.txt");if(File.Exists(f))atvInstalled=new HashSet<string>(File.ReadAllLines(f).Select(x=>x.Trim()).Where(x=>x!=""));}catch{}
  return atvInstalled??new HashSet<string>();
 }
 static readonly Dictionary<string,string> jwGenres=new Dictionary<string,string>{{"act","action"},{"ani","animation"},{"cmy","comédie"},{"crm","policier"},{"doc","documentaire"},{"drm","drame"},{"fml","famille"},{"fnt","fantastique"},{"hst","histoire"},{"hrr","horreur"},{"msc","musique"},{"rma","romance"},{"scf","SF"},{"spt","sport"},{"trl","thriller"},{"war","guerre"},{"wsn","western"},{"rly","téléréalité"},{"eur","européen"}};
 // the Apple TV's subscription apps, as JustWatch names them
 static readonly string[] myPackages={"nfx","nfa","prv","atp","dnp","cpd","cns","art","sxp","mlt"};
 static readonly Dictionary<string,string> platformCodes=new Dictionary<string,string>{{"netflix","nfx,nfa"},{"prime","prv"},{"amazon","prv"},{"disney","dnp"},{"canal","cpd,cns"},{"apple","atp"},{"arte","art"},{"m6","sxp"},{"6play","sxp"},{"molotov","mlt"},{"max","mxx"},{"hbo","mxx"},{"paramount","pmp,ppp"}};

 // ---- posters: several sources, always a real image file cached on the TV ----
 // JustWatch's poster, else IMDb's (by IMDb id, then by title and year), else iTunes. IMDb images are asked at 360 px.
 static string ResolvePoster(HttpClient c,string first,string imdbId,string title,string year,bool series){
  var tried=new HashSet<string>();
  Func<string,string> get=u=>{if(string.IsNullOrEmpty(u)||!tried.Add(u))return "";if(!u.StartsWith("http"))return File.Exists(u)?u:"";return CacheImage(c,u,"posters");};
  string path=get(first);if(path!="")return path;
  path=get(ImdbPoster(c,imdbId,"",false));if(path!="")return path;
  path=get(ImdbPoster(c,title,year,series));if(path!="")return path;
  try{path=get(ITunesFilm(title,year,series).Poster);}catch{}
  if(path=="")Tlog("poster none "+title);
  return path;
 }
 static string ImdbPoster(HttpClient c,string key,string year,bool series){
  if(string.IsNullOrWhiteSpace(key))return "";
  try{
   bool byId=Regex.IsMatch(key,@"^tt\d+$");string q=byId?key:Regex.Replace(Fold(key),@"[^a-z0-9 ]"," ").Trim();
   if(q=="")return "";
   using(var d=JsonDocument.Parse(c.GetStringAsync("https://v3.sg.media-imdb.com/suggestion/x/"+Uri.EscapeDataString(q)+".json").GetAwaiter().GetResult())){
    if(!d.RootElement.TryGetProperty("d",out var list))return "";
    JsonElement best=default;int bestScore=-1;
    foreach(var x in list.EnumerateArray()){
     if(!x.TryGetProperty("i",out var im)||Str(im,"imageUrl")=="")continue;
     string id=Str(x,"id"),kind=Str(x,"qid");int score=0;
     if(byId){if(id!=key)continue;score=10;}
     else{
      if(!id.StartsWith("tt"))continue;
      if(series?kind.StartsWith("tv"):kind=="movie")score+=2;
      if(year!=""&&x.TryGetProperty("y",out var y)&&y.ValueKind==JsonValueKind.Number&&y.GetInt32().ToString()==year)score+=3;
      if(Fold(Str(x,"l"))==Fold(key))score+=1;}
     if(score>bestScore){best=x;bestScore=score;}}
    if(bestScore<0)return "";
    return Regex.Replace(Str(best.GetProperty("i"),"imageUrl"),@"\._V1_.*\.jpg$","._V1_QL80_UX360_.jpg");
   }
  }catch(Exception x){Tlog("poster imdb "+x.GetType().Name);return "";}
 }
 // a poster: a coloured title card (shown if no image or while it loads), the image cropped to fit on top
 static View PosterView(FilmCard f,int x,int y,int pw,int ph){
  int h=0;foreach(char ch in f.Title)h=h*31+ch;
  float hue=(Math.Abs(h)%360)/360f;
  Color Hsv(float s,float v){float r=Math.Abs(hue*6-3)-1,g=2-Math.Abs(hue*6-2),b=2-Math.Abs(hue*6-4);
   Func<float,float> k=t=>((1-s)+s*Math.Clamp(t,0,1))*v;return new Color(k(r),k(g),k(b),1);}
  var frame=new View{Position2D=new Position2D(x,y),Size2D=new Size2D(pw,ph),BackgroundColor=Hsv(0.55f,0.32f),CornerRadius=new Vector4(12,12,12,12),ClippingMode=ClippingModeType.ClipChildren};
  frame.Add(new View{Position2D=new Position2D(0,ph/2),Size2D=new Size2D(pw,ph/2),BackgroundColor=Hsv(0.6f,0.18f)});
  frame.Add(Lbl(f.Title,10,ph/5,pw-20,ph*3/5,pw>=160?22:18,Color.White,HorizontalAlignment.Center));
  if(f.Year!="")frame.Add(Lbl(f.Year,10,ph-34,pw-20,24,15,new Color(1,1,1,0.7f),HorizontalAlignment.Center));
  if(f.Poster!="")frame.Add(CoverImage(f.Poster,pw,ph));
  return frame;
 }

 // tvOS apps refuse their web links ("Open URL failed") but take their own schemes (checked on the Apple TV, 2026-12-18)
 static string AppLink(string app,string web){
  if(string.IsNullOrEmpty(web))return "";
  switch(app){
   // Netflix on the Apple TV accepts its links but never follows them (tried 2026-12-20: title, watch, jbv, search,
   // running or freshly started): the app alone
   case "Netflix":return "";
   case "Prime Video":{var m=Regex.Match(web,@"gti=(amzn1\.dv\.gti\.[0-9a-f-]+)");return m.Success?"aiv://aiv/detail?gti="+m.Groups[1].Value:"";}
   case "Disney+":return Regex.Replace(web,@"^https://","disneyplus://");
   case "ARTE":return Regex.Replace(web,@"^https://","arte://");
   case "Molotov":return Regex.Replace(web,@"^https://","molotov://");
   case "CANAL+":return Regex.Replace(web,@"^https://","cplus://");
   case "TV":return Regex.Replace(web,@"\?.*$","");
  }
  return "";
 }
 // ---- Plex: the home library, on the server set in config/plex.txt (url=…, token=… if the server asks for one) ----
 static string plexUrl,plexToken,plexMachine;static DateTime plexLoaded=DateTime.MinValue;
 static bool PlexReady(HttpClient c){
  if((DateTime.UtcNow-plexLoaded).TotalMinutes<10)return plexUrl!=null&&plexMachine!=null;
  plexLoaded=DateTime.UtcNow;plexUrl=null;plexToken=null;
  try{
   string f=System.IO.Path.Combine(SharedDir("config"),"plex.txt");if(!File.Exists(f))return false;
   foreach(var line in File.ReadAllLines(f)){var kv=line.Split(new[]{'='},2);if(kv.Length<2)continue;
    if(kv[0].Trim()=="url")plexUrl=kv[1].Trim().TrimEnd('/');else if(kv[0].Trim()=="token")plexToken=kv[1].Trim();}
   if(plexUrl==null)return false;
   if(plexMachine==null)using(var d=JsonDocument.Parse(PlexGet(c,"/identity")))plexMachine=Str(d.RootElement.GetProperty("MediaContainer"),"machineIdentifier");
  }catch(Exception x){Tlog("plex config "+x.GetType().Name);}
  return plexUrl!=null&&!string.IsNullOrEmpty(plexMachine);
 }
 static string PlexGet(HttpClient c,string path){
  var req=new HttpRequestMessage(HttpMethod.Get,plexUrl+path);req.Headers.Add("Accept","application/json");
  if(!string.IsNullOrEmpty(plexToken))req.Headers.Add("X-Plex-Token",plexToken);
  using(var cts=new System.Threading.CancellationTokenSource(4000)){
   var resp=c.SendAsync(req,cts.Token).GetAwaiter().GetResult();
   if((int)resp.StatusCode==401)throw new UnauthorizedAccessException("plex 401");
   return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();}
 }
 // the title in the home library (same name, or original name, and the same year give or take one)
 static string PlexFind(HttpClient c,Screen s){
  // the French title first, then the original one ("L'Odyssée" is "The Odyssey" in the library)
  var names=new List<string>{s.Title};if(s.Original!=""&&Fold(s.Original)!=Fold(s.Title))names.Add(s.Original);
  foreach(var q in names){string hit=PlexSearch(c,s,q,names);if(hit!=null)return hit;}
  return null;
 }
 static string PlexSearch(HttpClient c,Screen s,string query,List<string> names){
  try{
   using(var d=JsonDocument.Parse(PlexGet(c,"/hubs/search?limit=8&query="+Uri.EscapeDataString(query)))){
    if(!d.RootElement.GetProperty("MediaContainer").TryGetProperty("Hub",out var hubs))return null;
    string want=s.Kind=="série"?"show":"movie";int y=int.TryParse(s.Year,out var yy)?yy:0;
    var keys=names.Select(Fold).ToList();
    foreach(var hub in hubs.EnumerateArray()){
     if(Str(hub,"type")!=want||!hub.TryGetProperty("Metadata",out var ms))continue;
     foreach(var m in ms.EnumerateArray()){
      int my=m.TryGetProperty("year",out var mv)&&mv.ValueKind==JsonValueKind.Number?mv.GetInt32():0;
      string t=Fold(Str(m,"title")),o=Fold(Str(m,"originalTitle"));
      bool same=keys.Any(k=>t==k||o==k||t.StartsWith(k+" "));
      if(same&&(y==0||my==0||Math.Abs(my-y)<=1)){
       string key=Str(m,"ratingKey");if(key=="")continue;
       return "plex://preplay/?metadataKey="+Uri.EscapeDataString("/library/metadata/"+key)+"&metadataType="+(want=="show"?2:1)+"&server="+plexMachine;}
     }}}
  }catch(UnauthorizedAccessException){Tlog("plex search 401: needs a token or the TV's network allowed without sign-in");}
  catch(Exception x){Tlog("plex search "+x.GetType().Name);}
  return null;
 }
 static string Plat(string n){
  n=Regex.Replace(n,@"\s*(Standard with Ads|with Ads|Amazon Channel|Apple TV channel|Premium)\s*$","",I).Trim();
  return n=="Amazon Prime Video"?"Prime Video":n=="Disney Plus"?"Disney+":n=="Canal+ Séries"?"Canal+":n=="Paramount Plus"?"Paramount+":n=="Apple TV"?"Apple TV+":n=="Arte"?"ARTE":n;
 }
 const string jwFields="objectType content(country:FR, language:\"fr\"){ title originalTitle originalReleaseYear posterUrl shortDescription genres{shortName} scoring{imdbScore imdbVotes} externalIds{imdbId} } offers(country:FR, platform:WEB){ monetizationType standardWebURL package{clearName shortName} }";
 static JsonDocument JustWatch(HttpClient c,string query,object vars){
  var req=new StringContent(JsonSerializer.Serialize(new{query,variables=vars}),System.Text.Encoding.UTF8,"application/json");
  var resp=c.PostAsync("https://apis.justwatch.com/graphql",req).GetAwaiter().GetResult();
  return JsonDocument.Parse(resp.Content.ReadAsStringAsync().GetAwaiter().GetResult());
 }
 static Screen ReadScreen(JsonElement n){
  var ct=n.GetProperty("content");var sc=new Screen{Title=Str(ct,"title"),Original=Str(ct,"originalTitle"),Kind=Str(n,"objectType")=="SHOW"?"série":"film",Desc=Str(ct,"shortDescription")};
  if(ct.TryGetProperty("originalReleaseYear",out var y)&&y.ValueKind==JsonValueKind.Number)sc.Year=y.GetInt32().ToString();
  if(ct.TryGetProperty("scoring",out var so)&&so.ValueKind==JsonValueKind.Object){
   if(so.TryGetProperty("imdbScore",out var v)&&v.ValueKind==JsonValueKind.Number)sc.Score=v.GetDouble();
   if(so.TryGetProperty("imdbVotes",out var vv)&&vv.ValueKind==JsonValueKind.Number)sc.Votes=(int)vv.GetDouble();}
  if(ct.TryGetProperty("externalIds",out var ex)&&ex.ValueKind==JsonValueKind.Object)sc.Id=Str(ex,"imdbId");
  if(ct.TryGetProperty("genres",out var gs))sc.Genres=string.Join(", ",gs.EnumerateArray().Select(g=>jwGenres.TryGetValue(Str(g,"shortName"),out var gn)?gn:"").Where(g=>g!="").Take(2));
  string pu=Str(ct,"posterUrl");if(pu!="")sc.Poster="https://images.justwatch.com"+pu.Replace("{profile}","s332").Replace("{format}","jpg");
  var incl=new List<string>();var rent=new List<string>();bool mine=false;
  if(n.TryGetProperty("offers",out var of))foreach(var o in of.EnumerateArray()){
   string mt=Str(o,"monetizationType"),name=Plat(Str(o.GetProperty("package"),"clearName")),code=Str(o.GetProperty("package"),"shortName");
   if(name.StartsWith("JustWatch"))continue;
   if(mt=="FLATRATE"||mt=="FREE"||mt=="ADS"){if(!incl.Contains(name))incl.Add(name);if(myPackages.Contains(code))mine=true;}
   // what can be opened on the Apple TV: included first, then rental in the Apple TV or Prime Video app
   string app=null,label=null;
   if((mt=="FLATRATE"||mt=="FREE"||mt=="ADS")&&atvForPackage.TryGetValue(code,out app))label=name;
   else if((mt=="RENT"||mt=="BUY")&&code=="itu"){app="TV";label="Apple TV (location)";}
   else if((mt=="RENT"||mt=="BUY")&&code=="amz"){app="Prime Video";label="Prime Video (location)";}
   if(app!=null&&(AtvInstalled().Count==0||AtvInstalled().Contains(app))&&!sc.Open.Any(x=>x[0]==label)){
    // the title's own page: the app opens, then the page in it
    string page=Str(o,"standardWebURL");
    page=AppLink(app,page);
    sc.Open.Add(new[]{label,Regex.IsMatch(page,@"^[a-z][a-z0-9+.-]*://[^\s|]+$")?"atvopen:"+app+"|"+page:"atv:"+app});}
   else if((mt=="RENT"||mt=="BUY")&&!rent.Contains(name))rent.Add(name);}
  // the user's own apps first
  sc.Open=sc.Open.OrderBy(x=>x[0].Contains("location")?1:0).ToList();
  incl=incl.OrderBy(x=>new[]{"Netflix","Prime Video","Apple TV+","Disney+","Canal+","ARTE","M6+","Molotov TV"}.Contains(x)?0:1).ToList();
  sc.Mine=mine;sc.Where=incl.Count>0?string.Join(", ",incl.Take(2)):rent.Count>0?"location ("+string.Join(", ",rent.Take(2))+")":"pas en streaming";
  return sc;
 }
 static string Votes(int v){var fr=CultureInfo.GetCultureInfo("fr-FR");return v>=1000000?(v/1e6).ToString("0.#",fr)+" M":v>=1000?(v/1000).ToString("0",fr)+" k":v.ToString();}
 static string ScreenLine(Screen s){return s.Title+" ("+(s.Score>0?"IMDb "+s.Score.ToString("0.0",CultureInfo.GetCultureInfo("fr-FR"))+", ":"")+s.Where+")";}
 static string ToolScreen(string q){
  string sys="Tu analyses une demande de films ou de séries. Nous sommes en "+DateTime.Now.Year+". Réponds en JSON uniquement : "+
   "{\"mode\":\"titre|similaire|suggestion|liste\",\"titre\":\"\",\"type\":\"film|serie|tous\",\"genres\":[],\"annee_min\":0,\"annee_max\":0,\"plateforme\":\"\",\"tri\":\"tendance|populaire|note\",\"pays\":[],\"titres\":[]}. "+
   "titre : la personne parle d’un titre précis (le donner dans \"titre\"). similaire : « comme X », « dans le genre de X » (X dans \"titre\"). "+
   "suggestion : une recommandation par genre, période, plateforme ou ambiance. liste : œuvres d’une personne ou d’un thème que les filtres ne peuvent pas exprimer ; "+
   "mets alors dans \"titres\" jusqu’à 10 titres réels que tu connais avec certitude. genres parmi : act (action), ani (animation), cmy (comédie), crm (policier, crime), doc (documentaire), drm (drame), fml (famille), fnt (fantastique), hst (histoire), hrr (horreur), rma (romance), scf (science-fiction), spt (sport), trl (thriller), war (guerre), wsn (western). "+
   "« récent », « nouveau », « du moment » : annee_min proche de "+DateTime.Now.Year+" et tri tendance. « culte », « les meilleurs » : tri note. plateforme : nom cité (Netflix, Disney, Prime, Canal, Apple, Arte, Max, Paramount…), « partout » si la personne dit peu importe, sinon vide. "+
   "pays : codes ISO à 2 lettres quand un pays est demandé (« argentin », « en Argentine », « qui se passe en Corée », « film français », « séries espagnoles ») : AR, KR, FR, ES… sinon []. "+
   "annee_min et annee_max restent à 0 sauf si une période est demandée (« récent », « des années 90 », « sorti cette année »). Exemples : "+
   "« C’est quoi la note de The Bear ? » → {\"mode\":\"titre\",\"titre\":\"The Bear\",\"type\":\"serie\"} ; "+
   "« Dune c’est bien ? » → {\"mode\":\"titre\",\"titre\":\"Dune\",\"type\":\"film\"} ; "+
   "« où regarder Succession » → {\"mode\":\"titre\",\"titre\":\"Succession\",\"type\":\"serie\"} ; "+
   "« des séries comme Breaking Bad » → {\"mode\":\"similaire\",\"titre\":\"Breaking Bad\",\"type\":\"serie\"} ; "+
   "« un bon film de SF sur Netflix » → {\"mode\":\"suggestion\",\"type\":\"film\",\"genres\":[\"scf\"],\"plateforme\":\"netflix\",\"tri\":\"populaire\"} ; "+
   "« des séries qui se passent en Argentine » → {\"mode\":\"suggestion\",\"type\":\"serie\",\"pays\":[\"AR\"],\"tri\":\"note\"} ; "+
   "« les films de Nolan » → {\"mode\":\"liste\",\"type\":\"film\",\"titres\":[\"Inception\",\"Interstellar\",\"The Dark Knight\"]}.";
  string js=OllamaChat(new[]{new[]{"system",sys},new[]{"user",q}},true,220);if(js==null)return null;
  string mode,title,type,plat,sort;var genres=new List<string>();var countries=new List<string>();int ymin,ymax;var listed=new List<string>();
  using(var d=JsonDocument.Parse(js)){var r=d.RootElement;mode=Str(r,"mode");title=Str(r,"titre");type=Str(r,"type");plat=Str(r,"plateforme").ToLowerInvariant();sort=Str(r,"tri");
   if(r.TryGetProperty("genres",out var g)&&g.ValueKind==JsonValueKind.Array)foreach(var x in g.EnumerateArray())if(x.ValueKind==JsonValueKind.String&&jwGenres.ContainsKey(x.GetString()))genres.Add(x.GetString());
   ymin=r.TryGetProperty("annee_min",out var a)&&a.ValueKind==JsonValueKind.Number?a.GetInt32():0;ymax=r.TryGetProperty("annee_max",out var b)&&b.ValueKind==JsonValueKind.Number?b.GetInt32():0;
   if(r.TryGetProperty("pays",out var pz)&&pz.ValueKind==JsonValueKind.Array)foreach(var x in pz.EnumerateArray())if(x.ValueKind==JsonValueKind.String&&Regex.IsMatch(x.GetString(),"^[A-Z]{2}$"))countries.Add(x.GetString());
   if(r.TryGetProperty("titres",out var ts)&&ts.ValueKind==JsonValueKind.Array)foreach(var x in ts.EnumerateArray().Take(10))if(x.ValueKind==JsonValueKind.String)listed.Add(x.GetString());}
  Tlog("screen "+mode+" titre="+title+" type="+type+" genres="+string.Join(",",genres)+" "+ymin+"-"+ymax+" plat="+plat+" tri="+sort+" pays="+string.Join(",",countries));
  assistBy="films";
  var objTypes=type=="film"?new[]{"MOVIE"}:type=="serie"?new[]{"SHOW"}:new[]{"MOVIE","SHOW"};
  var picks=new List<Screen>();string intro="";
  using(var c=WebClient(10)){
   c.DefaultRequestHeaders.UserAgent.Clear();c.DefaultRequestHeaders.UserAgent.ParseAdd("BelAirOS-TV/1.0");
   Func<string,Screen> find=t=>{
    using(var d=JustWatch(c,"query($q:String!,$o:[ObjectType!]){ popularTitles(country:FR, first:5, filter:{searchQuery:$q, objectTypes:$o}){ edges{ node{ "+jwFields+" } } } }",new{q=t,o=objTypes})){
     var all=d.RootElement.GetProperty("data").GetProperty("popularTitles").GetProperty("edges").EnumerateArray().Select(e=>ReadScreen(e.GetProperty("node"))).ToList();
     // the title that matches what was said, else the best known one
     // among titles that are or start with what was said ("Dune", "Dune - Première partie"), the best known
     string k=Fold(t);
     return all.Where(x=>Fold(x.Title)==k||Fold(x.Title).StartsWith(k+" ")).OrderByDescending(x=>x.Votes).FirstOrDefault()
      ??all.FirstOrDefault(x=>Fold(x.Title).Contains(k)||k.Contains(Fold(x.Title)))??all.OrderByDescending(x=>x.Votes).FirstOrDefault();}};
   if(mode=="titre"&&title!=""){
    var s=find(title);if(s==null)return "Je ne trouve pas « "+title+" ».";
    picks.Add(s);
    string desc=Regex.Match(s.Desc??"",@"^.{20,220}?[.!?](\s|$)").Value.Trim();
    intro=s.Title+" ("+s.Year+", "+s.Kind+(s.Genres!=""?", "+s.Genres:"")+") : "+(s.Score>0?"IMDb "+s.Score.ToString("0.0",CultureInfo.GetCultureInfo("fr-FR"))+" ("+Votes(s.Votes)+" votes). ":"")+
     (s.Where.StartsWith("location")?"En "+s.Where+".":s.Where=="pas en streaming"?"Pas disponible en streaming en France.":"Sur "+s.Where+".")+(desc!=""?" "+desc:"");
   }
   else if(mode=="similaire"&&title!=""){
    using(var d=JustWatch(c,"query($q:String!,$o:[ObjectType!]){ popularTitles(country:FR, first:1, filter:{searchQuery:$q, objectTypes:$o}){ edges{ node{ ... on MovieOrShow { content(country:FR, language:\"fr\"){ title } similarTitlesV2(country:FR, first:20){ edges{ node{ "+jwFields+" } } } } } } } }",new{q=title,o=objTypes})){
     var edges=d.RootElement.GetProperty("data").GetProperty("popularTitles").GetProperty("edges");
     if(edges.GetArrayLength()==0)return "Je ne trouve pas « "+title+" ».";
     var n0=edges[0].GetProperty("node");string base0=Str(n0.GetProperty("content"),"title");
     var baseS=find(base0);
     // in JustWatch's order of likeness, of the same kind and sharing a genre ("like Breaking Bad" is not Avatar)
     var baseG=new HashSet<string>((baseS?.Genres??"").Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries));
     picks=n0.GetProperty("similarTitlesV2").GetProperty("edges").EnumerateArray().Select(e=>ReadScreen(e.GetProperty("node")))
      .Where(x=>x.Score>=7&&x.Votes>=10000&&(baseS==null||x.Kind==baseS.Kind)&&(baseG.Count==0||x.Genres.Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries).Any(baseG.Contains))).Take(10).ToList();
     intro="Dans le genre de "+base0+" : ";}
   }
   else if(mode=="liste"&&listed.Count>0){
    var tasks=listed.Select(t=>Task.Run(()=>{try{return find(t);}catch{return null;}})).ToArray();Task.WaitAll(tasks,9000);
    picks=tasks.Where(t=>t.IsCompleted&&t.Result!=null).Select(t=>t.Result).GroupBy(x=>x.Title).Select(g=>g.First()).Take(10).ToList();
    intro="";}
   else{
    // suggestions: popular or trending titles with a good rating and enough votes, on the user's apps unless told otherwise
    string[] pk=plat=="partout"?null:plat!=""?platformCodes.Where(kv=>plat.Contains(kv.Key)).SelectMany(kv=>kv.Value.Split(',')).ToArray():myPackages;
    if(pk!=null&&pk.Length==0)pk=myPackages;
    var filter=new Dictionary<string,object>{{"objectTypes",objTypes},{"imdbScore",new{min=sort=="note"?8.0:7.4}},{"monetizationTypes",new[]{"FLATRATE","FREE","ADS"}}};
    if(genres.Count>0)filter["genres"]=genres;if(pk!=null)filter["packages"]=pk;
    if(countries.Count>0)filter["productionCountries"]=countries;
    int minVotes(Screen x)=>countries.Count>0?(x.Kind=="série"?800:1500):x.Kind=="série"?8000:15000;
    bool widened=false;
    if(ymin>0||ymax>0)filter["releaseYear"]=ymax>0?(object)new{min=ymin>0?ymin:1900,max=ymax}:new{min=ymin};
    // nothing that good: years dropped first, then a slightly lower rating
    for(int pass=0;pass<4&&picks.Count<3;pass++){
     if(pass==1)filter.Remove("releaseYear");if(pass==2)filter["imdbScore"]=new{min=7.0};
     if(pass==3){if(pk!=myPackages)break;filter.Remove("packages");widened=true;}
     using(var d=JustWatch(c,"query($f:TitleFilter,$s:PopularTitlesSorting!){ popularTitles(country:FR, first:40, sortBy:$s, filter:$f){ edges{ node{ "+jwFields+" } } } }",new{f=filter,s=sort=="tendance"?"TRENDING":"POPULAR"})){
      var all=d.RootElement.GetProperty("data").GetProperty("popularTitles").GetProperty("edges").EnumerateArray().Select(e=>ReadScreen(e.GetProperty("node"))).Where(x=>x.Votes>=minVotes(x)).ToList();
      picks=(sort=="note"?all.OrderByDescending(x=>x.Score):all.AsEnumerable()).Take(10).ToList();}}
    var names=new Dictionary<string,string>{{"AR","Argentine"},{"BR","Brésil"},{"MX","Mexique"},{"CO","Colombie"},{"CL","Chili"},{"ES","Espagne"},{"FR","France"},{"IT","Italie"},{"DE","Allemagne"},{"GB","Royaume-Uni"},{"US","États-Unis"},{"KR","Corée du Sud"},{"JP","Japon"},{"IN","Inde"},{"DK","Danemark"},{"SE","Suède"},{"NO","Norvège"},{"BE","Belgique"},{"IL","Israël"},{"TR","Turquie"},{"PL","Pologne"},{"IE","Irlande"},{"AU","Australie"},{"CA","Canada"},{"CN","Chine"},{"TW","Taïwan"},{"IS","Islande"},{"FI","Finlande"},{"NL","Pays-Bas"}};
    string where=string.Join(", ",countries.Select(cc=>names.TryGetValue(cc,out var nm)?nm:cc));
    string what=(type=="film"?"Films":type=="serie"?"Séries":"Films et séries")+(genres.Count>0?" ("+string.Join(", ",genres.Select(g=>jwGenres[g]))+")":"")+(where!=""?" – "+where:"");
    intro=what+(widened?" (rien sur tes applis, ailleurs)":pk==myPackages?" sur tes applis":plat!=""&&plat!="partout"?" sur "+plat:"")+" : ";
   }
   if(picks.Count==0)return "Je n’ai rien trouvé de bien noté pour cette demande.";
   // the home Plex library first, when it has the title
   int inPlex=0;
   try{using(var pc=new HttpClient{Timeout=TimeSpan.FromSeconds(5)}){
    if(PlexReady(pc)){
     var lt=picks.Select(p=>Task.Run(()=>PlexFind(pc,p))).ToArray();Task.WaitAll(lt,6000);
     for(int i=0;i<picks.Count;i++)if(lt[i].IsCompleted&&lt[i].Result!=null){var p=picks[i];inPlex++;
      p.Open.Insert(0,new[]{"Plex (chez toi)","atvopen:Plex|"+lt[i].Result});
      p.Where=p.Where=="pas en streaming"||p.Where.StartsWith("location")?"Plex":"Plex, "+p.Where.Split(new[]{", "},StringSplitOptions.None)[0];}
    }}}catch(Exception x){Tlog("plex "+x.GetType().Name);}
   if(inPlex>0)Tlog("plex found "+inPlex+"/"+picks.Count);
   if(inPlex>0&&mode=="titre"){
    var m0=Regex.Match(intro,@" Sur ([^.]+)\.");
    intro=m0.Success?intro.Replace(m0.Value," Dans ton Plex (et sur "+m0.Groups[1].Value+")."):Regex.Replace(intro,@" (?:En location[^.]*|Pas disponible en streaming en France)\.", " Dans ton Plex.");}
   // posters, fetched together
   var pt=picks.Select(p=>Task.Run(()=>ResolvePoster(c,p.Poster,p.Id,p.Title,p.Year,p.Kind=="série"))).ToArray();Task.WaitAll(pt,9000);
   var films=new List<FilmCard>();
   for(int i=0;i<picks.Count;i++){var p=picks[i];films.Add(new FilmCard{Title=p.Title,Year=p.Year,Genre=(p.Score>0?"★ "+p.Score.ToString("0.0",CultureInfo.GetCultureInfo("fr-FR")):"")+(p.Votes>0?" · "+Votes(p.Votes):""),Poster=pt[i].IsCompleted?pt[i].Result:"",Where=p.Where,Kind=p.Kind,Open=p.Open});}
   assistModule=new AssistModule{Kind="screen",Films=films};
   if(mode=="titre")return intro;
   return intro+string.Join(" ; ",picks.Take(5).Select(ScreenLine))+(picks.Count>5?" ; et "+(picks.Count-5)+" autres sur la carte":"")+".";
  }
 }
 static readonly Dictionary<string,string> moreLabels=new Dictionary<string,string>{{"films","JustWatch · IMDb"},{"recettes","carnet de recettes"},{"itinéraire","Transitous (IDFM)"},{"maison","Home Assistant"},{"mémoire","mémoire de l’assistant"},{"minuteur","minuteur"},{"tv","TV"},{"programme tv","xmltvfr.fr"},{"actualités","flux d’actualités"},{"sports","ESPN"},{"wikipédia","Wikipédia"},{"agenda","Google Agenda"}};
}
