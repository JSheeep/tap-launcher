using System; using System.Linq; using System.Text; using System.Diagnostics; using System.Threading.Tasks;
using Winnow;
Console.OutputEncoding = Encoding.UTF8;
void Note(string t, string s) => Console.WriteLine($"::notice title=Probe {t}::" + s.Replace("%","%25").Replace("\r","").Replace("\n","%0A"));
var tests = new (string code, string text)[] {
 ("es","Hola, ¿puedes llamarme mañana después de las tres?"),("fr","Bonjour, pouvez-vous me rappeler demain après trois heures ?"),("de","Können Sie mich morgen nach drei Uhr zurückrufen?"),("it","Buongiorno, può richiamarmi domani dopo le tre?"),("pt","Olá, você pode me ligar amanhã depois das três?"),
 ("nl","Kunt u mij morgen na drie uur terugbellen?"),("pl","Czy może Pan do mnie zadzwonić jutro po trzeciej?"),("ru","Вы можете перезвонить мне завтра после трёх?"),("uk","Ви можете передзвонити мені завтра після третьої?"),("tr","Beni yarın saat üçten sonra arayabilir misiniz?"),("sv","Kan du ringa mig i morgon efter klockan tre?"),("el","Μπορείτε να με καλέσετε αύριο μετά τις τρεις;")};
var o = new StringBuilder();
foreach (var (c, t) in tests) if (Translation.Detect(t) != c) o.AppendLine($"DETECT {c} -> {Translation.Detect(t)}");
foreach (var t in new[]{"What time is the meeting tomorrow?","I am in the car, call me","die hard","hello","pizza","The patient tolerated treatment well","an die","la la land","Me too","on time","To do: call mom","no","Can you send it to me?"}) if (Translation.Detect(t) != "en") o.AppendLine($"DETECT en '{t}' -> {Translation.Detect(t)}");
foreach (var (t,c) in new[]{("où est la gare","fr"),("merci beaucoup","fr"),("guten Morgen","de"),("wo ist der Bahnhof","de"),("dov'è la stazione","it"),("grazie mille","it"),("bom dia","pt"),("onde fica a estação","pt"),("dónde está el baño","es"),("gracias por todo","es"),("hoe gaat het","nl"),("dzień dobry","pl"),("Je ne comprends pas","fr"),("Ich verstehe das nicht","de"),("Non capisco","it"),("Não entendo","pt"),("no entiendo","es"),("¿cómo estás?","es"),("Hvala","en"),("ich liebe dich","de"),("je t'aime","fr"),("ti amo","it"),("Ik begrijp het niet","nl")}) if (Translation.Detect(t) != c) o.AppendLine($"DETECT {c} '{t}' -> {Translation.Detect(t)}");
Note("detect", o.Length==0?"all right":o.ToString()); o.Clear();
var tcs = new TaskCompletionSource(); int left = tests.Length; var gate = new object();
Translation.Fetch(tests.Select(t=>t.code), (c, wrong) => { lock (gate) {
  if (wrong != null) o.AppendLine($"{c} FAILED {wrong.GetType().Name} {wrong.Message}");
  else try {
    var w = Stopwatch.StartNew();
    var a = Translation.Do("Good morning. Your appointment is on Tuesday at 10:30, please bring your list of medicines.", "en", c); var ta = w.ElapsedMilliseconds; w.Restart();
    var b = Translation.Do(tests.First(t=>t.code==c).text, c, "en"); 
    o.AppendLine($"{c} [{ta} ms] {a}\n   [{w.ElapsedMilliseconds} ms] {b}");
  } catch (Exception ex) { o.AppendLine($"{c} BROKEN {ex.GetType().Name} {ex.Message} {ex.StackTrace?.Split('\n').FirstOrDefault()}"); }
  if (--left == 0) tcs.SetResult(); } });
await tcs.Task;
Note("languages", o.ToString()); o.Clear();
try { o.AppendLine("fr>de " + Translation.Do("Où est la gare ?", "fr", "de")); } catch (Exception ex) { o.AppendLine(ex.Message); }
var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); 
foreach (var dir in System.IO.Directory.GetDirectories(System.IO.Path.Combine(root,"Winnow","translate"))) o.AppendLine(System.IO.Path.GetFileName(dir)+" "+System.IO.Directory.GetFiles(dir).Sum(f=>new System.IO.FileInfo(f).Length)/1e6);
Note("missing", string.Join(" ", new[]{("say","es")}.Select(x=>Translation.Read("how do you say good night in french")+"")));
Note("sizes", o.ToString()); o.Clear();
if (OperatingSystem.IsWindows()) {
  Stats.Read(); await Task.Delay(500); var w = Stopwatch.StartNew(); var s = Stats.Read();
  Note("stats", $"{s} fans {s.Fans.Count} in {w.ElapsedMilliseconds} ms\n{Stats.Processor} | {Stats.Graphics}\n" + string.Join("\n", new[]{"AMD Ryzen 7 9800X3D 8-Core Processor","Intel(R) Core(TM) i7-1065G7 CPU @ 1.30GHz","AMD Radeon RX 9070 XT"}.Select(Stats.Bare)));
}
namespace Winnow { static class Log { public static void Write(string a, Exception b) => Console.WriteLine($"::notice title=Probe log::{a} {b.Message}"); } static class Updates { public const string Current = "0.40.0"; } }
