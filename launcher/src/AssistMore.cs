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
 sealed class RowItem { public string Badge="",BadgeColor="",Title="",Sub="",Right="",Image=""; }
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
    else{var t=Regex.Match(h[1],@"netflix\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?title/(\d+)");if(t.Success){url="https://www.netflix.com/title/"+t.Groups[1].Value;break;}}
   }
  }catch(Exception x){Tlog("assist appsearch "+x.GetType().Name);}
  Tlog("assist appsearch "+app+" "+(url??"none")+" "+sw.ElapsedMilliseconds+"ms");
  pendingRemap.Enqueue(url!=null?"atvurl:"+url:"atv:"+app);paused=false;assistBy="apple tv";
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
 static int ModuleHeightMore(AssistModule m){return m.Kind=="rows"?Math.Min(6,m.Rows.Count)*56:m.Kind=="wiki"?236:-1;}
 static bool BuildModuleMore(View box,AssistModule m,int w){
  var dim=new Color(1,1,1,.6f);var faint=new Color(1,1,1,.08f);
  if(m.Kind=="rows"){
   for(int i=0;i<Math.Min(6,m.Rows.Count);i++){var r=m.Rows[i];int y=i*56;
    box.Add(new View{Position2D=new Position2D(0,y),Size2D=new Size2D(w,48),BackgroundColor=faint,CornerRadius=new Vector4(14,14,14,14)});
    int x0=16;
    if(r.Image!=""){box.Add(new ImageView{ResourceUrl=r.Image,Position2D=new Position2D(10,y+6),Size2D=new Size2D(36,36),FittingMode=FittingModeType.ShrinkToFit});x0=58;}
    else if(r.Badge!=""){Color bg;try{bg=new Color("#"+(r.BadgeColor!=""?r.BadgeColor:"7C5CFF"));}catch{bg=new Color("#7C5CFF");}
     int bw=Math.Max(44,Math.Min(110,14+r.Badge.Length*12));
     box.Add(new View{Position2D=new Position2D(10,y+8),Size2D=new Size2D(bw,32),BackgroundColor=bg,CornerRadius=new Vector4(16,16,16,16)});
     box.Add(Lbl(r.Badge,10,y+8,bw,32,r.Badge.Length>4?14:17,Color.White,HorizontalAlignment.Center));x0=bw+22;}
    int rw=r.Right!=""?Math.Min(230,20+r.Right.Length*11):0;
    if(r.Sub!=""){box.Add(Lbl(r.Title,x0,y+2,w-x0-rw-12,26,19,Color.White));box.Add(Lbl(r.Sub,x0,y+26,w-x0-rw-12,20,14,dim));}
    else box.Add(Lbl(r.Title,x0,y,w-x0-rw-12,48,20,Color.White));
    if(rw>0)box.Add(Lbl(r.Right,w-rw-12,y,rw,48,17,dim,HorizontalAlignment.End));}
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
 static readonly Dictionary<string,string> moreLabels=new Dictionary<string,string>{{"maison","Home Assistant"},{"mémoire","mémoire de l’assistant"},{"minuteur","minuteur"},{"tv","TV"},{"programme tv","xmltvfr.fr"},{"actualités","flux d’actualités"},{"sports","ESPN"},{"wikipédia","Wikipédia"},{"agenda","Google Agenda"}};
}
