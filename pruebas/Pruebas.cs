// Pruebas automáticas de MiDeck. Se ejecutan con Probar.cmd y tardan menos de un minuto.
// Abren una copia de MiDeck en este PC, en otro puerto y con datos de ejemplo, y un OBS simulado.
// No pulsan teclas, no cambian el sonido ni el brillo y no tocan el MiDeck que tengas instalado.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class Pruebas
{
    const int Port = 8799;
    static readonly string Phone = new string('a', 32), Dir = AppDomain.CurrentDomain.BaseDirectory;
    static int good, bad;
    static string version = "";

    class Answer { public int Code; public string Body = ""; public Dictionary<string, object> Data { get { return Json.Parse(Body); } } }

    [STAThread]
    static int Main(string[] args)
    {
        // La copia que se prueba es este mismo programa, abierto otra vez.
        if (args.Length > 0 && args[0] == "--mideck")
            return (int)typeof(Program).GetMethod("Main", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { new[] { "--local", "--oculto" } });
        Console.OutputEncoding = Encoding.UTF8;
        Prepare();
        Process deck = null;
        try
        {
            Pages();
            deck = Process.Start(new ProcessStartInfo(Path.Combine(Dir, "Pruebas.exe"), "--mideck") { UseShellExecute = false, WorkingDirectory = Dir, RedirectStandardOutput = true });
            deck.OutputDataReceived += delegate { }; deck.BeginOutputReadLine();
            if (!Until(10, () => Get("/api/botones").Code == 200)) { Test("MiDeck se abre", () => false); return End(); }
            Access(); Settings(); BackUps(); Favourites(); WithObs(); Diaries();
        }
        finally { if (deck != null && !deck.HasExited) { deck.Kill(); deck.WaitForExit(5000); } }
        return End();
    }

    static int End()
    {
        Console.WriteLine();
        Console.WriteLine(bad == 0 ? "Todo bien: " + good + " pruebas." : "FALLAN " + bad + " de " + (good + bad) + " pruebas.");
        return bad == 0 ? 0 : 1;
    }

    static void Test(string name, Func<bool> f)
    {
        bool ok; string why = "";
        try { ok = f(); } catch (Exception e) { ok = false; why = " (" + e.GetBaseException().Message + ")"; }
        if (ok) good++; else bad++;
        Console.WriteLine((ok ? "  bien   " : "  FALLA  ") + name + why);
    }

    static bool Until(double seconds, Func<bool> f)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); ; Thread.Sleep(100))
        {
            try { if (f()) return true; } catch (Exception) { }
            if (DateTime.UtcNow > end) return false;
        }
    }

    // ---- Datos de ejemplo
    static string FirstConfig;
    static void Prepare()
    {
        foreach (string f in new[] { "obs.json", "usos.json", "registro.txt", "registro.anterior.txt", "control.log", "config.respaldo.json", "contadores.json" }) File.Delete(Path.Combine(Dir, f));
        if (Directory.Exists(Path.Combine(Dir, "copias"))) foreach (string f in Directory.GetFiles(Path.Combine(Dir, "copias"), "????-??-??.json")) File.Delete(f);
        string id; using (var h = SHA256.Create()) id = BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(Phone))).Replace("-", "").ToLowerInvariant();
        File.WriteAllText(Path.Combine(Dir, "pin.txt"), "123456");
        File.WriteAllText(Path.Combine(Dir, "telefonos.json"), "{\"telefonos\":[{\"id\":\"" + id + "\",\"nombre\":\"Prueba\",\"visto\":\"\",\"fotos\":false}]}");
        FirstConfig = "{\"puerto\":" + Port + ",\"avisarVersiones\":false,\"obs\":{\"direccion\":\"ws://127.0.0.1:4467\",\"clave\":\"clave-de-prueba\"},\"paginas\":[" +
            "{\"nombre\":\"General\",\"botones\":[" + Counter(1) + "," + Counter(2) + "," + Counter(3) + "," + Counter(4) + "," + Counter(5) + ",{\"texto\":\"Mal\",\"tipo\":\"abrir\",\"valor\":\"C:\\\\no-existe-123.exe\"},{\"texto\":\"Mas\",\"tipo\":\"carpeta\",\"valor\":\"c1\"}]}," +
            "{\"nombre\":\"Directo\",\"botones\":[{\"texto\":\"Juego\",\"tipo\":\"obs\",\"valor\":\"preparar:Juego\"},{\"texto\":\"Final\",\"tipo\":\"obs\",\"valor\":\"preparar:Final\"},{\"texto\":\"Micro\",\"tipo\":\"nivel\",\"valor\":\"obs:Micro\"},{\"texto\":\"Nada\",\"tipo\":\"nivel\",\"valor\":\"obs:No existe\"}," +
            "{\"texto\":\"Empezar\",\"tipo\":\"macro\",\"valor\":[\"esperarobs\",\"obs:escena:Juego\",\"esperar:200\",\"obs:grabar:si\"]}]}," +
            "{\"nombre\":\"Mas\",\"carpeta\":\"c1\",\"botones\":[" + Counter(6) + "]}]}";
        File.WriteAllText(Path.Combine(Dir, "config.json"), FirstConfig, new UTF8Encoding(false));
    }
    static string Counter(int n) { return "{\"texto\":\"Cuenta " + n + "\",\"tipo\":\"contador\",\"valor\":\"prueba0" + n + ":\"}"; }

    // ---- Peticiones
    static Answer Ask(string method, string path, string body, Dictionary<string, string> headers)
    {
        var r = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + Port + path);
        r.Method = method; r.Timeout = 8000; r.Proxy = null;
        foreach (var h in headers) r.Headers[h.Key] = h.Value;
        if (method == "POST") { var b = Encoding.UTF8.GetBytes(body ?? ""); r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
        WebResponse w;
        try { w = r.GetResponse(); } catch (WebException e) { if (e.Response == null) throw; w = e.Response; }
        using (w) using (var s = new StreamReader(w.GetResponseStream(), Encoding.UTF8)) return new Answer { Code = (int)((HttpWebResponse)w).StatusCode, Body = s.ReadToEnd() };
    }
    static Dictionary<string, string> Me { get { return new Dictionary<string, string> { { "X-Pin", "123456" }, { "X-Telefono", Phone } }; } }
    static Answer Get(string path) { return Ask("GET", path, null, Me); }
    static Answer Post(string path, string body) { return Ask("POST", path, body, Me); }
    static Answer Editor(string method, string path, string body)
    {
        var h = new Dictionary<string, string> { { "X-Editor", "1" } }; if (version != "") h["X-Version"] = version;
        return Ask(method, "/api/editor/" + path, body, h);
    }

    static Dictionary<string, object> Config() { var a = Editor("GET", "config", null).Data; version = Json.Str(a, "version"); return Json.Obj(a, "config"); }
    static Answer Save(Dictionary<string, object> c) { var a = Editor("POST", "config", Json.Write(c)); if (a.Code == 200) version = Json.Str(a.Data, "version"); return a; }
    static bool Change(Action<Dictionary<string, object>> f) { var c = Config(); f(c); return Save(c).Code == 200; }

    static List<Dictionary<string, object>> PagesNow() { return Program.Items(Get("/api/botones").Data, "paginas"); }
    static string PageNames() { return string.Join(",", PagesNow().ConvertAll(p => Json.Str(p, "nombre")).ToArray()); }
    static int IdOf(string page, string text)
    {
        foreach (var p in PagesNow()) if (Json.Str(p, "nombre") == page) foreach (var b in Program.Items(p, "botones")) if (Json.Str(b, "texto") == text) return int.Parse(Json.Str(b, "id"));
        throw new Exception("no está el botón " + text + " en " + page);
    }
    static Answer Press(string page, string text) { return Post("/api/pulsar/" + IdOf(page, text), ""); }
    static object At(string list, int n) { var o = Get("/api/estado").Data[list]; int k = 0; foreach (var x in (System.Collections.IEnumerable)o) if (k++ == n) return x; return null; }
    static bool Lit(string page, string text) { return (bool)At("activos", IdOf(page, text)); }
    static bool Next(string page, string text) { int id = IdOf(page, text); foreach (var x in (System.Collections.IEnumerable)Get("/api/estado").Data["previos"]) if ((int)x == id) return true; return false; }
    static string Slider(string page, string text) { var one = Json.Obj(Json.Obj(Get("/api/estado").Data, "niveles"), IdOf(page, text).ToString()); return Json.Str(one, "v") + "/" + Json.Str(one, "mudo"); }

    // ---- Páginas del teléfono y del editor
    static string Script(string file)
    {
        string h = File.ReadAllText(Path.Combine(Dir, file), Encoding.UTF8); var s = new StringBuilder();
        foreach (Match m in Regex.Matches(h, "<script>(.*?)</script>", RegexOptions.Singleline)) s.AppendLine(m.Groups[1].Value);
        return s.ToString();
    }

    static void Pages()
    {
        Console.WriteLine("Páginas");
        Test("el panel del teléfono funciona en navegadores antiguos (JavaScript ES5)", () =>
        {
            // El motor de Internet Explorer solo entiende ES5: si lo acepta, un teléfono antiguo también.
            File.WriteAllText(Path.Combine(Dir, "panel.tmp"), Script("index.html") + File.ReadAllText(Path.Combine(Dir, "iconos.js"), Encoding.UTF8), Encoding.Unicode);
            File.WriteAllText(Path.Combine(Dir, "mirar.js"), "var f=new ActiveXObject('Scripting.FileSystemObject').OpenTextFile(WScript.Arguments(0),1,false,-1);try{new Function(f.ReadAll());WScript.Echo('BIEN')}catch(e){WScript.Echo('MAL '+e.message)}");
            var p = Process.Start(new ProcessStartInfo("cscript.exe", "//nologo //E:{16d51579-a30b-4c8b-a276-0ff4dc41e755} \"" + Path.Combine(Dir, "mirar.js") + "\" \"" + Path.Combine(Dir, "panel.tmp") + "\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
            string o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            if (!o.StartsWith("BIEN")) throw new Exception(o.Trim());
            return true;
        });
        Test("el panel no usa CSS ni funciones que el teléfono no tiene", () =>
        {
            var m = Regex.Match(File.ReadAllText(Path.Combine(Dir, "index.html"), Encoding.UTF8), "display: *grid|object-fit|\\bfetch\\(|\\.webp|\\.closest\\(");
            if (m.Success) throw new Exception(m.Value);
            return true;
        });
        foreach (string file in new[] { "index.html", "editor.html" })
        {
            string f = file;
            Test(f + " no repite nombres ni identificadores", () =>
            {
                string h = File.ReadAllText(Path.Combine(Dir, f), Encoding.UTF8); var seen = new HashSet<string>();
                foreach (Match m in Regex.Matches(h, "(?m)^  function (\\w+)\\(")) if (!seen.Add(m.Groups[1].Value)) throw new Exception(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(h.Substring(h.IndexOf("<body")), " id=\"([\\w-]+)\"")) if (!seen.Add("#" + m.Groups[1].Value)) throw new Exception(m.Groups[1].Value);
                foreach (Match m in Regex.Matches(Script(f), "\\$\\(['\"]([\\w-]+)['\"]\\)")) if (!seen.Contains("#" + m.Groups[1].Value) && m.Groups[1].Value != "theme") throw new Exception("falta #" + m.Groups[1].Value);
                return true;
            });
        }
    }

    static void Access()
    {
        Console.WriteLine("Seguridad");
        var wrong = Me; wrong["X-Pin"] = "000000";
        Test("con un PIN incorrecto no entra", () => Ask("GET", "/api/botones", null, wrong).Code == 401);
        Test("el editor rechaza a otras webs", () => Ask("GET", "/api/editor/config", null, new Dictionary<string, string>()).Code == 403);
        Test("no se ofrecen archivos del PC", () => Get("/config.json").Code == 404 && Get("/registro.txt").Code == 404 && Get("/copias/x").Code == 404);
        Test("un número de botón que no existe se rechaza", () => Post("/api/pulsar/9999", "").Code == 400);
        Test("pulsar con el panel antiguo no hace nada", () => { var h = Me; h["X-Version"] = "vieja"; return Ask("POST", "/api/pulsar/0", "", h).Code == 409 && Ask("POST", "/api/nivel/0", "{\"valor\":5}", h).Code == 409; });
    }

    static void Settings()
    {
        Console.WriteLine("Configuración");
        string before = Json.Write(Config());
        foreach (string wrong in new[] {
            "nivel|\"\"", "nivel|\"obs:\"", "nivel|\"programa:..\\\\x.exe\"", "nivel|\"programa:x\"", "obs|\"preparar:\"", "obs|\"escena:\"", "teclas|\"Ctrl+NoExiste\"", "brillo|\"200\"", "inventado|\"x\"",
            "macro|[]", "macro|[\"nivel:volumen\"]", "macro|[\"esperar:70000\"]", "macro|[\"macro:x\"]", "atem|\"programa:x\"", "momento|\"500:x\"" })
        {
            var one = wrong.Split(new[] { '|' }, 2);
            Test("se rechaza un botón mal hecho: " + one[0] + " " + one[1], () => { var c = Config(); ((dynamic)c["paginas"])[0]["botones"][0] = Json.Parse("{\"texto\":\"x\",\"tipo\":\"" + one[0] + "\",\"valor\":" + one[1] + "}"); return Save(c).Code == 400; });
        }
        Test("un deslizador no puede ser la segunda función", () => { var c = Config(); ((dynamic)c["paginas"])[0]["botones"][5]["largo"] = Json.Parse("{\"texto\":\"\",\"tipo\":\"nivel\",\"valor\":\"volumen\"}"); return Save(c).Code == 400; });
        foreach (string wrong in new[] { "{\"cuando\":\"escenaobs\",\"tipo\":\"bloquear\"}", "{\"cuando\":\"nunca\",\"tipo\":\"bloquear\"}", "{\"cuando\":\"graba\",\"tipo\":\"atem\",\"valor\":\"x\"}", "{\"cuando\":\"hora\",\"hora\":\"25:00\",\"tipo\":\"bloquear\"}" })
        {
            string w = wrong;
            Test("se rechaza una acción automática mal hecha: " + w, () => { var c = Config(); c["automaticas"] = new object[] { Json.Parse(w) }; return Save(c).Code == 400; });
        }
        Test("se rechaza una cámara mal elegida para una escena", () => { var c = Config(); c["atem"] = Json.Parse("{\"direccion\":\"\",\"escenas\":{\"Juego\":\"x\"}}"); return Save(c).Code == 400; });
        Test("nada de lo rechazado se ha guardado", () => Json.Write(Config()) == before);
        Test("no se guarda sobre una versión más nueva", () => { var c = Config(); version = "vieja"; int code = Save(c).Code; Config(); return code == 400; });
    }

    static void BackUps()
    {
        Console.WriteLine("Copias automáticas");
        string dir = Path.Combine(Dir, "copias");
        Test("al abrir se guarda la del día, sin la contraseña de OBS", () => { string f = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + ".json"); return File.Exists(f) && !File.ReadAllText(f).Contains("clave-de-prueba"); });
        for (int i = 1; i <= 16; i++) File.WriteAllText(Path.Combine(dir, "2020-01-" + i.ToString("00") + ".json"), "{\"paginas\":[{\"nombre\":\"P\",\"botones\":[{},{}]}]}");
        File.WriteAllText(Path.Combine(dir, "2020-01-16.json"), "dañada");
        Test("al cambiar los botones se quedan las 14 últimas", () => Change(c => c["reposo"] = 7) && Directory.GetFiles(dir).Length == 14);
        Test("la lista empieza por la de hoy y salta las dañadas", () => { var l = Json.Parse("{\"l\":" + Editor("GET", "copias", null).Body + "}"); var all = Program.Items(l, "l"); return all.Count == 13 && Json.Str(all[0], "dia") == DateTime.Now.ToString("yyyy-MM-dd") && Json.Str(all[1], "botones") == "2"; });
        Test("la de hoy lleva el último cambio", () => Json.Str(Editor("GET", "copias/" + DateTime.Now.ToString("yyyy-MM-dd"), null).Data, "reposo") == "7");
        Test("no se puede leer otro archivo por ahí", () => Editor("GET", "copias/config", null).Code == 400 && Editor("GET", "copias/2020-99", null).Code == 400);
    }

    static void Favourites()
    {
        Console.WriteLine("Favoritos");
        Test("sin usar nada, no aparece", () => PageNames() == "General,Directo,Mas");
        for (int n = 1; n <= 3; n++) for (int k = 0; k < 3; k++) Press("General", "Cuenta " + n);
        Test("con tres botones muy usados, tampoco", () => PageNames() == "General,Directo,Mas");
        for (int k = 0; k < 3; k++) Press("Mas", "Cuenta 6");
        Test("con cuatro, aparece la primera y en orden", () => { var p = PagesNow(); return Json.Str(p[0], "nombre") == "Favoritos" && string.Join(",", Program.Items(p[0], "botones").ConvertAll(b => Json.Str(b, "texto")).ToArray()) == "Cuenta 1,Cuenta 2,Cuenta 3,Cuenta 6"; });
        Test("sus botones funcionan", () => Json.Str(Press("Favoritos", "Cuenta 6").Data, "cuenta") == "4");
        Test("una carpeta vuelve a su página, no a Favoritos", () => { var p = PagesNow(); return Json.Str(p[int.Parse(Json.Str(p[3], "padre"))], "nombre") == "General"; });
        Test("usar otro no la cambia el mismo día", () => { for (int k = 0; k < 9; k++) Press("General", "Cuenta 5"); return Program.Items(PagesNow()[0], "botones").Count == 4; });
        Test("marcar uno en el editor lo pone el primero", () => Change(c => ((dynamic)c["paginas"])[0]["botones"][3]["favorito"] = true) && Json.Str(Program.Items(PagesNow()[0], "botones")[0], "texto") == "Cuenta 4");
        Test("«solo los marcados» deja solo ese", () => Change(c => c["favoritos"] = "marcados") && Program.Items(PagesNow()[0], "botones").Count == 1);
        Test("«no mostrarla» la quita", () => Change(c => c["favoritos"] = "no") && PageNames() == "General,Directo,Mas");
        Test("no se guarda en config.json", () => !File.ReadAllText(Path.Combine(Dir, "config.json")).Contains("\"Favoritos\""));
    }

    static void WithObs()
    {
        Console.WriteLine("OBS");
        Test("sin OBS, sus botones avisan", () => Press("Directo", "Juego").Code == 400);
        Test("la comprobación se niega sin su botón", () => Get("/api/revisar").Code == 400);
        var obs = new FakeObs(4467, "clave-de-prueba");
        Test("se conecta con contraseña", () => Until(10, () => Json.Str(Get("/api/estado").Data, "obs") == "True"));
        Test("aparece «Mi OBS» con sus escenas y su sonido", () => Until(6, () => PageNames() == "General,Directo,Mi OBS,Mas") && string.Join(",", Program.Items(PagesNow()[2], "botones").ConvertAll(b => Json.Str(b, "texto")).ToArray()) == "Juego,Cámara,Final,Micro,Comprobar,Panel OBS");
        Test("cambia si se añade una escena", () => { lock (obs) obs.Scenes.Insert(0, "Nueva"); bool ok = Until(8, () => Program.Items(PagesNow()[2], "botones").Count == 7); lock (obs) obs.Scenes.Remove("Nueva"); return ok && Until(8, () => Program.Items(PagesNow()[2], "botones").Count == 6); });
        Test("cambiar de escena", () => Press("Mi OBS", "Final").Code == 200 && obs.Scene == "Final" && Until(3, () => Lit("Mi OBS", "Final") && !Lit("Mi OBS", "Juego")));

        Test("preparar: el primer toque no se emite", () => Press("Directo", "Juego").Code == 200 && obs.Studio && obs.Preview == "Juego" && obs.Scene == "Final" && Until(3, () => Next("Directo", "Juego") && Next("Mi OBS", "Juego") && !Lit("Directo", "Juego")));
        Thread.Sleep(700);
        Test("preparar: el segundo la pasa al aire", () => Press("Directo", "Juego").Code == 200 && obs.Scene == "Juego" && Until(3, () => Lit("Directo", "Juego") && !Next("Directo", "Juego")));
        Test("preparar: la escena anterior no vuelve al aire con un solo toque", () => { bool swapped = obs.Preview == "Final"; Press("Directo", "Final"); return swapped && obs.Scene == "Juego" && Until(3, () => Next("Directo", "Final")); });
        Thread.Sleep(700); Press("Directo", "Final"); Thread.Sleep(100); Press("Directo", "Juego"); Thread.Sleep(700); Press("Directo", "Juego");
        Test("preparar: un doble toque rápido no la emite", () => { int id = IdOf("Directo", "Final"); Post("/api/pulsar/" + id, ""); Post("/api/pulsar/" + id, ""); return obs.Preview == "Final" && obs.Scene == "Juego"; });
        Test("preparar: la que ya está al aire lo dice", () => Press("Directo", "Juego").Body.Contains("ya está al aire"));

        Test("deslizador: lee el volumen", () => Until(3, () => Slider("Directo", "Micro") == "100/False"));
        Test("deslizador: lo cambia", () => Post("/api/nivel/" + IdOf("Directo", "Micro"), "{\"valor\":50}").Code == 200 && Math.Abs(obs.Volume - 0.125) < 0.001 && Until(3, () => Slider("Directo", "Micro") == "50/False"));
        Test("deslizador: un toque silencia", () => Press("Directo", "Micro").Code == 200 && obs.Muted && Until(3, () => Slider("Directo", "Micro") == "50/True"));
        Test("deslizador: una fuente que no existe sale apagada", () => Slider("Directo", "Nada") == "-1/False");
        Test("deslizador: no sirve para otros botones", () => Post("/api/nivel/" + IdOf("Directo", "Juego"), "{\"valor\":50}").Code == 400);

        Func<string, string> row = name => { foreach (var f in Program.Items(Get("/api/revisar").Data, "filas")) if (Json.Str(f, "nombre") == name) return Json.Str(f, "estado"); return ""; };
        Test("comprobación: ve el micrófono silenciado y el espacio", () => row("Micrófono") == "mal" && row("Escena") == "bien" && row("Espacio para grabar") == "bien" && row("ATEM") == "");
        Test("comprobación: ve el disco lleno y la escena vacía", () => { obs.Free = 2000; obs.Empty = true; bool ok = row("Espacio para grabar") == "mal" && row("Escena") == "mal"; obs.Free = 200000; obs.Empty = false; return ok; });

        Test("comprobación: puede empezar el directo", () => Post("/api/revisar", "{\"que\":\"directo\"}").Code == 200 && obs.Live && Post("/api/revisar", "{\"que\":\"parar\"}").Code == 400);
        Test("se guardan acciones que dependen de OBS", () => Change(c => c["automaticas"] = Json.Parse("{\"l\":[" +
            "{\"id\":\"a1\",\"activa\":true,\"cuando\":\"graba\",\"tipo\":\"avisos\"},{\"id\":\"a2\",\"activa\":true,\"cuando\":\"nograba\",\"tipo\":\"avisossi\"}," +
            "{\"id\":\"a3\",\"activa\":true,\"cuando\":\"escenaobs\",\"escena\":\"Cámara\",\"tipo\":\"escena\",\"valor\":\"Final\"},{\"id\":\"a4\",\"activa\":false,\"cuando\":\"graba\",\"tipo\":\"escena\",\"valor\":\"Final\"}]}")["l"]));
        Func<string> log = () => { string f = Path.Combine(Dir, "control.log"); return File.Exists(f) ? File.ReadAllText(f).Replace("\r\n", " ").Trim() : ""; };
        Test("una macro cambia de escena y empieza a grabar", () => { Press("Directo", "Empezar"); return obs.Scene == "Juego" && obs.Recording; });
        Test("al empezar a grabar se ejecuta su acción, y no la desactivada", () => Until(4, () => log() == "avisos True") && obs.Scene == "Juego");
        Test("al cambiar de escena se ejecuta la suya", () => { obs.Scene = "Cámara"; return Until(4, () => obs.Scene == "Final"); });
        Test("al dejar de grabar también", () => { obs.Recording = false; return Until(4, () => log() == "avisos True avisos False"); });
        Test("dos escenas que se llaman una a otra se paran", () =>
        {
            Change(c => c["automaticas"] = Json.Parse("{\"l\":[{\"id\":\"b1\",\"activa\":true,\"cuando\":\"escenaobs\",\"escena\":\"Juego\",\"tipo\":\"escena\",\"valor\":\"Final\"},{\"id\":\"b2\",\"activa\":true,\"cuando\":\"escenaobs\",\"escena\":\"Final\",\"tipo\":\"escena\",\"valor\":\"Juego\"}]}")["l"]);
            obs.Scene = "Juego";
            return Until(12, () => Editor("GET", "automaticas", null).Body.Contains("se repet"));
        });
        obs.Stop();
        Test("al cerrar OBS, «Mi OBS» se queda", () => Until(8, () => Json.Str(Get("/api/estado").Data, "obs") == "False") && PageNames().Contains("Mi OBS"));
    }

    static void Diaries()
    {
        Console.WriteLine("Registro");
        Test("un botón que falla queda apuntado", () => Press("General", "Mal").Code == 400 && File.ReadAllText(Path.Combine(Dir, "registro.txt")).Contains("Un botón no funcionó"));
        Test("no apunta la contraseña de OBS ni el PIN", () => { string t = File.ReadAllText(Path.Combine(Dir, "registro.txt")); return !t.Contains("clave-de-prueba") && !t.Contains("123456"); });
        Test("el informe se crea y no lleva datos privados", () =>
        {
            typeof(Program).GetMethod("LoadConfig", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            string t = Diary.Report();
            return t.Contains("Informe de MiDeck " + Updates.Version) && t.Contains("OBS conectado.") && t.Contains("Un botón no funcionó") && !t.Contains("clave-de-prueba") && !t.Contains(Environment.UserName + "\\");
        });
        Test("el informe tapa la carpeta del usuario y las direcciones", () => { string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return Diary.Clean("x " + home + "\\a 192.168.1.20 127.0.0.1") == "x %USERPROFILE%\\a x.x.x.x 127.0.0.1"; });
    }
}

// Lo justo de OBS (obs-websocket 5) para estas pruebas.
class FakeObs
{
    public List<string> Scenes = new List<string> { "Final", "Cámara", "Juego" }; // OBS las da de abajo arriba
    public volatile string Scene = "Juego", Preview = "Juego";
    public volatile bool Studio, Recording, Live, Muted, Empty;
    public double Volume = 1, Free = 200000;
    readonly HttpListener web = new HttpListener();
    readonly List<WebSocket> open = new List<WebSocket>();
    readonly string key;

    public FakeObs(int port, string key)
    {
        this.key = key;
        web.Prefixes.Add("http://127.0.0.1:" + port + "/"); web.Start();
        new Thread(delegate()
        {
            try { while (true) { var w = web.GetContext().AcceptWebSocketAsync(null).Result.WebSocket; lock (open) open.Add(w); new Thread(delegate() { try { Talk(w); } catch (Exception) { } }) { IsBackground = true }.Start(); } }
            catch (Exception) { }
        }) { IsBackground = true }.Start();
    }

    public void Stop() { lock (open) foreach (var w in open) w.Abort(); web.Close(); }

    static Dictionary<string, object> D(params object[] a) { var d = new Dictionary<string, object>(); for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = a[i + 1]; return d; }
    static string Hash(string s) { using (var h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(s))); }
    static void Send(WebSocket w, object o) { w.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(Json.Write(o))), WebSocketMessageType.Text, true, CancellationToken.None).Wait(); }
    static object[] List(string k, IEnumerable<string> names) { var l = new List<object>(); foreach (string n in names) l.Add(D(k, n)); return l.ToArray(); }

    void Talk(WebSocket w)
    {
        Send(w, D("op", 0, "d", D("rpcVersion", 1, "authentication", D("salt", "sal", "challenge", "reto"))));
        var buf = new byte[65536];
        while (true)
        {
            var r = w.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result;
            if (r.MessageType == WebSocketMessageType.Close) return;
            var m = Json.Parse(Encoding.UTF8.GetString(buf, 0, r.Count)); var d = Json.Obj(m, "d");
            if (Json.Str(m, "op") == "1")
            {
                if (Json.Str(d, "authentication") != Hash(Hash(key + "sal") + "reto")) { w.CloseAsync((WebSocketCloseStatus)4009, "clave", CancellationToken.None).Wait(); return; }
                Send(w, D("op", 2, "d", D("negotiatedRpcVersion", 1)));
                continue;
            }
            bool ok = true; var o = Reply(Json.Str(d, "requestType"), Json.Obj(d, "requestData") ?? D(), ref ok);
            Send(w, D("op", 7, "d", D("requestId", d["requestId"], "requestStatus", D("result", ok, "code", ok ? 100 : 600), "responseData", o)));
        }
    }

    Dictionary<string, object> Reply(string t, Dictionary<string, object> q, ref bool ok)
    {
        string scene = Json.Str(q, "sceneName"), input = Json.Str(q, "inputName");
        lock (this)
        {
            if (input != "" && input != "Micro") { ok = false; return null; }
            switch (t)
            {
                case "GetRecordStatus": return D("outputActive", Recording, "outputPaused", false, "outputTimecode", "00:00:05.000");
                case "GetStreamStatus": return D("outputActive", Live, "outputTimecode", "00:00:05.000", "outputReconnecting", false, "outputSkippedFrames", 0, "outputTotalFrames", 1000, "outputBytes", 0);
                case "GetCurrentProgramScene": return D("currentProgramSceneName", Scene);
                case "GetSceneList": return D("currentProgramSceneName", Scene, "currentPreviewSceneName", Studio ? Preview : null, "scenes", List("sceneName", Scenes));
                case "GetInputList": return D("inputs", List("inputName", new[] { "Micro", "Imagen" }));
                case "GetInputVolume": return D("inputVolumeMul", Volume);
                case "GetInputMute": return D("inputMuted", Muted);
                case "GetSpecialInputs": return D("mic1", "Micro");
                case "GetStats": return D("availableDiskSpace", Free);
                case "GetSceneItemList": return D("sceneItems", Empty ? new object[0] : new object[] { D("sceneItemId", 1, "sourceName", "Fondo", "sceneItemEnabled", true) });
                case "GetStudioModeEnabled": return D("studioModeEnabled", Studio);
                case "GetCurrentPreviewScene": if (!Studio) ok = false; return D("currentPreviewSceneName", Preview);
                case "SetStudioModeEnabled": Studio = (bool)q["studioModeEnabled"]; Preview = Scene; return D();
                case "SetCurrentPreviewScene": if (!Studio || !Scenes.Contains(scene)) ok = false; else Preview = scene; return D();
                case "TriggerStudioModeTransition": string was = Scene; Scene = Preview; Preview = was; return D();
                case "SetCurrentProgramScene": if (!Scenes.Contains(scene)) ok = false; else Scene = scene; return D();
                case "SetInputVolume": Volume = Convert.ToDouble(q["inputVolumeMul"]); return D();
                case "ToggleInputMute": Muted = !Muted; return D();
                case "StartRecord": Recording = true; return D();
                case "StartStream": Live = true; return D();
                case "StopRecord": Recording = false; return D();
            }
            ok = false; return null;
        }
    }
}