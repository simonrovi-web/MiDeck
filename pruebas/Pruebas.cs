// Pruebas automáticas de MiDeck. Se ejecutan con Probar.cmd y tardan menos de un minuto.
// Abren una copia de MiDeck en este PC, en otro puerto y con datos de ejemplo, y un OBS simulado.
// No pulsan teclas, no cambian el sonido ni el brillo y no tocan el MiDeck que tengas instalado.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class Pruebas
{
    static int Port = 18799, ObsPort = 4467;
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
        // Van en cuatro partes a la vez, cada una en su carpeta y con sus puertos.
        bool atem = args.Length > 0 && args[0] == "--atem", tools = args.Length > 0 && args[0] == "--util", studio = args.Length > 0 && args[0] == "--obs"; var others = new List<Process>(); var said = new[] { "", "", "" };
        if (atem) { Port = 18798; ObsPort = 4468; }
        else if (tools) { Port = 18797; ObsPort = 4469; }
        else if (studio) { Port = 18796; ObsPort = 4470; }
        else foreach (int i in new[] { 0, 1, 2 })
        {
            string to = Path.Combine(Dir, Part[i]); Directory.CreateDirectory(to);
            foreach (string f in new[] { "Pruebas.exe", "index.html", "editor.html", "iconos.js" }) File.Copy(Path.Combine(Dir, f), Path.Combine(to, f), true);
            var other = Process.Start(new ProcessStartInfo(Path.Combine(to, "Pruebas.exe"), "--" + Part[i]) { UseShellExecute = false, WorkingDirectory = to, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 });
            other.OutputDataReceived += (o, e) => { if (e.Data != null) said[i] += e.Data + "\r\n"; }; other.BeginOutputReadLine(); others.Add(other);
        }
        Prepare();
        Process deck = null;
        try
        {
            if (!atem && !tools && !studio) Pages();
            deck = Process.Start(new ProcessStartInfo(Path.Combine(Dir, "Pruebas.exe"), "--mideck") { UseShellExecute = false, WorkingDirectory = Dir, RedirectStandardOutput = true });
            deck.OutputDataReceived += delegate { }; deck.BeginOutputReadLine();
            if (!Until(10, () => Get("/api/botones").Code == 200)) { Test("MiDeck se abre", () => false); return End(); }
            if (atem) { WithAtem(); return End(); }
            if (tools) { Tools(); Languages(); return End(); }
            if (studio) { WithObs(); Diaries(); return End(); }
            Access(); Settings(); BackUps(); Favourites(); Films(); Searches(); Links(); Pads(); PhoneRights(); Brands();
            for (int i = 0; i < 3; i++)
            {
                others[i].WaitForExit();
                var sum = Regex.Match(said[i], "(\\d+) bien, (\\d+) mal"); Console.Write(sum.Success ? said[i].Substring(0, sum.Index).TrimEnd() + "\r\n" : said[i]);
                if (sum.Success) { good += int.Parse(sum.Groups[1].Value); bad += int.Parse(sum.Groups[2].Value); } else Test("las pruebas de la parte " + Part[i] + " terminan", () => false);
            }
        }
        finally { if (deck != null && !deck.HasExited) { deck.Kill(); deck.WaitForExit(5000); } }
        return End();
    }

    // Lee sin bloquear: si no, MiDeck no podría apuntar mientras tanto y la prueba fallaría a ratos.
    static string Peek(string f)
    {
        try { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s)) return r.ReadToEnd(); }
        catch (FileNotFoundException) { return ""; }
    }

    static int End()
    {
        Console.WriteLine();
        if (Port != 18799) { Console.WriteLine(good + " bien, " + bad + " mal"); return 0; }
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
    static readonly string[] Part = { "atem", "util", "obs" };
    static string FirstConfig; const string Other = "fedcba98765432100123456789abcdef";
    static void Prepare()
    {
        foreach (string f in new[] { "obs.json", "atem.json", "usos.json", "registro.txt", "registro.anterior.txt", "control.log", "config.respaldo.json", "contadores.json", "capitulos.json", "informes.json", "marcador.json", "falso-media.txt", "herramientas.json", "abierto.txt" }) File.Delete(Path.Combine(Dir, f));
        foreach (string f in new[] { "perfiles", "intercom", "buscar" }) if (Directory.Exists(Path.Combine(Dir, f))) Directory.Delete(Path.Combine(Dir, f), true);
        if (Directory.Exists(Path.Combine(Dir, "copias"))) foreach (string f in Directory.GetFiles(Path.Combine(Dir, "copias"), "????-??-??.json")) File.Delete(f);
        Func<string, string> print = p => { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(p))).Replace("-", "").ToLowerInvariant(); };
        File.WriteAllText(Path.Combine(Dir, "pin.txt"), "123456");
        File.WriteAllText(Path.Combine(Dir, "telefonos.json"), "{\"telefonos\":[{\"id\":\"" + print(Phone) + "\",\"nombre\":\"Prueba\",\"visto\":\"\",\"fotos\":false},{\"id\":\"" + print(Other) + "\",\"nombre\":\"Otro\",\"visto\":\"\",\"fotos\":false}]}");
        FirstConfig = "{\"puerto\":" + Port + ",\"avisarVersiones\":false,\"chatPrueba\":" + (Port == 18797 ? 6677 : 6667) + ",\"obs\":{\"direccion\":\"ws://127.0.0.1:" + ObsPort + "\",\"clave\":\"clave-de-prueba\"},\"paginas\":[" +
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
    static bool Sent(Seat s, string t) { s.Send(t); return true; }
    static Answer Press(string page, string text) { return Post("/api/pulsar/" + IdOf(page, text), ""); }
    static object At(string list, int n) { var o = Get("/api/estado").Data[list]; int k = 0; foreach (var x in (System.Collections.IEnumerable)o) if (k++ == n) return x; return null; }
    static bool Lit(string page, string text) { return (bool)At("activos", IdOf(page, text)); }
    static bool Next(string page, string text) { int id = IdOf(page, text); foreach (var x in (System.Collections.IEnumerable)Get("/api/estado").Data["previos"]) if ((int)x == id) return true; return false; }
    static string Slider(string page, string text) { var one = Json.Obj(Json.Obj(Get("/api/estado").Data, "niveles"), IdOf(page, text).ToString()); return Json.Str(one, "v") + "/" + Json.Str(one, "mudo"); }

    // ---- Conexión: varias peticiones por la misma, páginas comprimidas y guardadas
    static string Raw(Stream s, string ask, out byte[] body)
    {
        var b = Encoding.UTF8.GetBytes(ask); s.Write(b, 0, b.Length);
        var head = new StringBuilder(); int c; while (!head.ToString().EndsWith("\r\n\r\n") && (c = s.ReadByte()) >= 0) head.Append((char)c);
        var m = System.Text.RegularExpressions.Regex.Match(head.ToString(), @"Content-Length: (\d+)"); body = new byte[m.Success ? int.Parse(m.Groups[1].Value) : 0];
        for (int i = 0, n; i < body.Length && (n = s.Read(body, i, body.Length - i)) > 0;) i += n;
        return head.ToString();
    }

    static void Links()
    {
        Console.WriteLine("Conexión");
        string who = "Host: 127.0.0.1:" + Port + "\r\nX-Pin: 123456\r\nX-Telefono: " + Phone + "\r\n"; byte[] d;
        Func<Func<Stream, bool>, bool> with = f => { using (var c = new TcpClient("127.0.0.1", Port)) { c.ReceiveTimeout = 4000; return f(c.GetStream()); } };
        Test("una conexión sirve para varias peticiones", () => with(s => { for (int i = 0; i < 5; i++) { if (!Raw(s, "GET /api/estado HTTP/1.1\r\n" + who + "\r\n", out d).Contains("Connection: keep-alive") || !Encoding.UTF8.GetString(d).StartsWith("{")) return false; } return true; }));
        Test("tras una orden con datos, la siguiente petición se entiende", () => with(s => { string h = Raw(s, "POST /api/volumen/x HTTP/1.1\r\n" + who + "Content-Length: 5\r\n\r\nhola!", out d); return !h.Contains(" 200 ") && Raw(s, "GET /api/estado HTTP/1.1\r\n" + who + "\r\n", out d).Contains(" 200 "); }));
        Test("si no sabe dónde acaba lo recibido, cierra", () => with(s => Raw(s, "POST /api/estado HTTP/1.1\r\n" + who + "Content-Length: 9000000\r\n\r\n" + new string('a', 1 << 20), out d).Contains("Connection: close")) && with(s => Raw(s, "POST /api/estado HTTP/1.1\r\n" + who + "Transfer-Encoding: chunked\r\n\r\n", out d).Contains("Connection: close")));
        Test("cierra si se lo piden", () => with(s => Raw(s, "GET / HTTP/1.1\r\n" + who + "Connection: close\r\n\r\n", out d).Contains("Connection: close") && s.ReadByte() < 0));
        Test("cada petición comprueba su propio PIN", () => with(s => Raw(s, "GET /api/estado HTTP/1.1\r\n" + who + "\r\n", out d).Contains(" 200 ") && Raw(s, "GET /api/estado HTTP/1.1\r\nHost: 127.0.0.1:" + Port + "\r\nX-Telefono: " + Phone + "\r\n\r\n", out d).Contains(" 401 ")));
        Test("la página va comprimida, es la misma y no se baja dos veces", () => with(s =>
        {
            string h = Raw(s, "GET / HTTP/1.1\r\n" + who + "Accept-Encoding: gzip, br\r\n\r\n", out d), tag = System.Text.RegularExpressions.Regex.Match(h, @"ETag: (\S+)").Groups[1].Value;
            byte[] plain; using (var z = new System.IO.Compression.GZipStream(new MemoryStream(d), System.IO.Compression.CompressionMode.Decompress)) using (var m = new MemoryStream()) { z.CopyTo(m); plain = m.ToArray(); }
            if (!h.Contains("Content-Encoding: gzip") || tag == "" || d.Length * 3 > plain.Length || !plain.SequenceEqual(File.ReadAllBytes(Path.Combine(Dir, "index.html")))) return false;
            return Raw(s, "GET / HTTP/1.1\r\n" + who + "Accept-Encoding: gzip\r\nIf-None-Match: " + tag + "\r\n\r\n", out d).Contains(" 304 ") && Raw(s, "GET / HTTP/1.1\r\n" + who + "Accept-Encoding: gzip\r\nIf-None-Match: \"vieja\"\r\n\r\n", out d).Contains(" 200 ") && d.Length > 1000;
        }));
        Test("sin compresión, la página llega entera", () => with(s => !Raw(s, "GET / HTTP/1.1\r\n" + who + "\r\n", out d).Contains("gzip") && d.Length == new FileInfo(Path.Combine(Dir, "index.html")).Length));
    }

    // ---- Mando de juegos: las teclas se apuntan en control.log en vez de pulsarse
    static void Pads()
    {
        Console.WriteLine("Mando de juegos");
        string path = Path.Combine(Dir, "control.log"); File.Delete(path); var before = Config();
        Func<string> log = () => Peek(path).Trim();
        Func<string, string> hi = k => "{\"pin\":\"123456\",\"telefono\":\"" + Phone + "\",\"clave\":\"" + k + "\"}";
        Func<string, bool> save = v => Change(c => { var one = Program.Items(Program.Items(c, "paginas")[0], "botones")[0]; one["texto"] = "Mando"; one["tipo"] = "mando"; one["valor"] = Json.Parse("{\"l\":" + v + "}")["l"]; });
        try
        {
            Test("mando: sin su botón no se puede usar", () => { using (var s = new Seat(Port, "/api/mando", hi("x"), false)) return Until(3, () => s["error"] != ""); });
            Test("mando: se rechazan controles que no valen", () => !save("[]") && !save("[\"izq:wasd\"]") && !save("[\"izq:wasd\",\"der:raton\",\"A:Nada\"]") && !save("[\"izq:wasd\",\"der:raton\",\"Q:A\"]") && !save("[\"izq:nada\",\"der:raton\"]") && !save("\"A:B\""));
            string plain = "[\"izq:wasd\",\"der:raton\",\"A:Espacio\",\"B:Espacio\",\"RT:Clic\",\"X:\"]";
            Test("mando: se guarda", () => save(plain));
            string key = "";
            Test("mando: el botón lo abre con sus controles", () => { var m = Json.Obj(Press("General", "Mando").Data, "mando"); key = Json.Str(m, "clave"); return key != "" && Json.Str(Json.Obj(m, "controles"), "A") == "Espacio"; });
            using (var s = new Seat(Port, "/api/mando", hi(key), false))
            {
                Test("mando: aprieta, mantiene y suelta", () => { s.Send("+A"); s.Send("+A"); s.Send("+RT"); s.Send("-A"); s.Send("-RT"); return Until(3, () => log() == "+Espacio +Clic -Espacio -Clic"); });
                Test("mando: el joystick pulsa y suelta sus direcciones", () => { File.Delete(path); s.Send("L1"); s.Send("L9"); s.Send("L8"); s.Send("L0"); return Until(3, () => log() == "+W +D -W -D"); });
                Test("mando: dos botones con la misma tecla no se pisan", () => { File.Delete(path); s.Send("+A"); s.Send("+B"); s.Send("-A"); s.Send("m1,1"); s.Send("-B"); return Until(3, () => log() == "+Espacio m1,1 -Espacio"); });
                Test("mando: mueve la cámara con límite y no hace caso de lo demás", () => { File.Delete(path); s.Send("+Z"); s.Send("+X"); s.Send("tHola"); s.Send("kWin"); s.Send("mx,1"); s.Send("m5000,-3"); return Until(3, () => log() == "m1000,-3"); });
                Func<int[]> moved = () => { int x = 0, y = 0, c = 0; foreach (var w in log().Split(' ')) if (w.StartsWith("m")) { var p = w.Substring(1).Split(','); x += int.Parse(p[0]); y += int.Parse(p[1]); c++; } return new[] { x, y, c }; };
                Test("mando: reparte la cámara en pasos sin perder nada", () => { File.Delete(path); s.Send("s24"); for (int i = 0; i < 25; i++) { s.Send("m40,-7"); Thread.Sleep(15); } Thread.Sleep(200); var m = moved(); s.Send("s0"); return m[0] == 1000 && m[1] == -175 && m[2] > 50; });
                Test("mando: la cámara gira a su velocidad y para sola si el teléfono calla", () => { File.Delete(path); s.Send("v1000,0"); Thread.Sleep(800); var a = moved(); Thread.Sleep(300); var b = moved(); return a[0] > 250 && a[0] < 420 && a[2] > 30 && b[0] == a[0]; });
                Test("mando: la cámara para al soltar", () => { File.Delete(path); s.Send("v1000,0"); Thread.Sleep(150); s.Send("v0,0"); Thread.Sleep(80); var a = moved(); Thread.Sleep(150); return a[0] > 50 && moved()[0] == a[0]; });
                Test("mando: girar poco a poco aprieta a ratos, y a fondo del todo", () =>
                {
                    File.Delete(path); s.Send("g0"); s.Send("L1"); s.Send("g40"); Thread.Sleep(700); s.Send("g0"); s.Send("L0"); Thread.Sleep(100);
                    string t = log(); int d = t.Split(' ').Count(w => w == "+D"), u = t.Split(' ').Count(w => w == "-D"); bool ok = d >= 4 && d <= 9 && u == d && t.Split(' ').Count(w => w == "+W") == 1 && !t.Contains("+A");
                    File.Delete(path); s.Send("g-100"); Thread.Sleep(400); s.Send("gno"); return ok && Until(3, () => log() == "+A -A");
                });
                Test("mando: responde para medir la conexión", () => { s.Send("e12345"); return Until(3, () => s["eco"] == "12345"); });
                Test("mando: contesta aunque le sigan llegando órdenes", () => { for (int i = 1; i <= 60; i++) { s.Send("+A"); s.Send("e" + (5000 + i)); s.Send("-A"); } return Until(4, () => s["eco"] == "5060"); });
                Test("mando: si se corta, suelta todo", () => { File.Delete(path); s.Send("L1"); s.Send("+RT"); if (!Until(3, () => log() == "+W +Clic")) return false; s.Dispose(); return Until(7, () => log().Contains("-W") && log().Contains("-Clic")); });
            }
            Test("mando: se rechazan nombres, modos y teclas seguidas que no valen", () => { string b = "[\"izq:wasd\",\"der:raton\","; return !save(b + "\"nA:Un nombre larguísimo\"]") && !save(b + "\"fA:siempre\"]") && !save(b + "\"A:Q > Nada\"]") && !save(b + "\"A:Q >\"]") && !save(b + "\"A:Q>W>E>R>T>Y>U>I>O\"]") && !save(b + "\"r9:Q\"]") && !save(b + "\"r1:Circulo\"]") && !save(b + "\"juego:juego\"]") && !save(b + "\"juego:a\\b.exe\"]") && !save(b + "\"modo:otro\"]") && !save(b + "\"estilo:otro\"]"); });
            Func<string, string> open = v => { save(v); return Json.Str(Json.Obj(Press("General", "Mando").Data, "mando"), "clave"); };
            Test("mando: repite mientras se aprieta y suelta al final", () => { using (var s = new Seat(Port, "/api/mando", hi(open("[\"izq:wasd\",\"der:raton\",\"A:Clic\",\"fA:turbo\"]")), false)) { File.Delete(path); s.Send("+A"); Thread.Sleep(650); s.Send("-A"); Thread.Sleep(150); var l = log().Split(' '); int d = l.Count(w => w == "+Clic"); Thread.Sleep(200); return d >= 5 && d <= 9 && l.Count(w => w == "-Clic") == d && log().Split(' ').Length == l.Length; } });
            Test("mando: varias teclas seguidas, en orden y sin acumular", () => { using (var s = new Seat(Port, "/api/mando", hi(open("[\"izq:wasd\",\"der:raton\",\"A:Q > Ctrl+E > Clic\"]")), false)) { File.Delete(path); s.Send("+A"); s.Send("-A"); s.Send("+A"); s.Send("-A"); Thread.Sleep(700); return log() == "+Q -Q +Ctrl+E -Ctrl+E +Clic -Clic"; } });
            Test("mando: el círculo pulsa la opción elegida", () => { using (var s = new Seat(Port, "/api/mando", hi(open("[\"izq:wasd\",\"der:raton\",\"R3:Circulo\",\"r3:2\",\"nr3:Pistola\"]")), false)) { File.Delete(path); s.Send("+R3"); s.Send("-R3"); s.Send("+r3"); s.Send("-r3"); s.Send("+r4"); return Until(3, () => log() == "+2 -2"); } });
            Test("mando: avisa si otro teléfono usa el mismo, y no al volver a entrar", () => { string k = open("[\"izq:wasd\",\"der:raton\",\"A:Q\"]"); using (var a = new Seat(Port, "/api/mando", hi(k), false)) { a.Send("e1"); if (!Until(3, () => a["eco"] == "1")) return false; using (var b = new Seat(Port, "/api/mando", hi(k), false)) { b.Send("e2"); if (!Until(3, () => b["eco"] == "2")) return false; } using (var c = new Seat(Port, "/api/mando", hi(k).Replace(Phone, Other), false)) return Until(3, () => c["aviso"].Contains("Otro teléfono")); } });
            Test("mando: un joystick vacío no pulsa nada", () => { save("[\"izq:no\",\"der:no\",\"A:Espacio\"]"); var k = Json.Str(Json.Obj(Press("General", "Mando").Data, "mando"), "clave"); using (var t = new Seat(Port, "/api/mando", hi(k), false)) { File.Delete(path); t.Send("L1"); t.Send("m9,9"); t.Send("+A"); bool ok = Until(3, () => log() == "+Espacio"); return ok; } });
            string fake = Path.Combine(Dir, "falso-xbox.txt");
            Test("mando de Xbox: sin controlador, lo explica", () => { File.Delete(fake); save("[\"izq:wasd\",\"der:raton\",\"modo:xbox\"]"); return Press("General", "Mando").Body.Contains("controlador"); });
            Test("mando de Xbox: botones, gatillos y joysticks graduales", () =>
            {
                File.WriteAllText(fake, "");
                try
                {
                    string k = open("[\"izq:wasd\",\"der:raton\",\"modo:xbox\"]");
                    using (var s = new Seat(Port, "/api/mando", hi(k), false))
                    {
                        File.Delete(path); s.Send("+A"); s.Send("+RT"); s.Send("l50,-100"); s.Send("r-100,0"); s.Send("-A"); s.Send("m5,5"); s.Send("L1");
                        if (!Until(3, () => log() == "x1000,0,0,0,0,0,0 x1000,0,255,0,0,0,0 x1000,0,255,16383,32767,0,0 x1000,0,255,16383,32767,-32767,0 x0,0,255,16383,32767,-32767,0")) return false;
                        s.Send("+Y"); if (!Until(3, () => s["vibra"] == "0" || s["vibra"] == "200")) return false; s.Dispose();
                    }
                    return Until(7, () => log().EndsWith("x0,0,0,0,0,0,0 xfuera"));
                }
                finally { File.Delete(fake); }
            });
            save(plain);
            Test("mando: al quitar el botón deja de funcionar", () => { using (var s = new Seat(Port, "/api/mando", hi(key), false)) { File.Delete(path); s.Send("L1"); if (!Until(3, () => log() == "+W")) return false; save("[\"izq:flechas\",\"der:raton\"]"); s.Send("p"); return Until(4, () => log() == "+W -W"); } });
        }
        finally { File.Delete(path); Config(); Save(before); }
    }

    // ---- Vídeo y música, con un reproductor inventado
    static void Films()
    {
        Console.WriteLine("Vídeo y música");
        string film = Path.Combine(Dir, "falso-media.txt"); var before = Config();
        Action<string> put = t => File.WriteAllText(film, t);
        Func<string, string, Answer> ask = (what, v) => Post("/api/media/orden", "{\"que\":\"" + what + "\",\"valor\":\"" + v + "\"}");
        Func<string, string> now = k => Json.Str(Get("/api/media").Data, k);
        Func<int> pos = () => int.Parse(now("pos"));
        put("Uno|300");
        try
        {
            Test("vídeo: se ve lo que suena, cuánto dura y que se puede mover", () => Until(4, () => now("titulo") == "Uno" && now("dur") == "300" && now("mover") == "True"));
            Test("vídeo: va a un punto y salta adelante y atrás", () => ask("mover", "100").Code == 200 && pos() >= 100 && pos() <= 102 && ask("saltar", "10").Code == 200 && pos() >= 110 && pos() <= 113 && ask("saltar", "-60").Code == 200 && pos() >= 50 && pos() <= 54);
            Test("vídeo: no se sale por los extremos", () => ask("saltar", "-3600").Code == 200 && pos() <= 1 && ask("mover", "9999").Code == 200 && pos() >= 298);
            Test("vídeo: rechaza órdenes raras", () => ask("mover", "x").Code == 400 && ask("nada", "1").Code == 400 && ask("parar", "9999").Code == 400 && ask("youtube", "borrar").Code == 400 && ask("fuente", "otra").Code == 400);
            Test("vídeo: repite el tramo marcado hasta quitarlo", () =>
            {
                ask("mover", "50"); if (ask("tramo", "desde").Code != 200 || now("desde") != "50") return false;
                if (ask("tramo", "hasta").Code != 400) return false; // el final no puede ir en el mismo sitio
                ask("mover", "53"); if (ask("tramo", "hasta").Code != 200 || now("hasta") != "53") return false;
                if (!Until(2, () => pos() <= 51)) return false;
                if (!Until(5, () => pos() >= 52) || !Until(3, () => pos() <= 51)) return false;
                ask("tramo", "quitar"); return now("desde") == "-1" && Until(6, () => pos() >= 55);
            });
            Test("vídeo: para al terminar, y un anuncio de otra duración no cuenta", () =>
            {
                ask("mover", "100"); if (ask("parar", "-1").Code != 200 || now("alfin") != "True") return false;
                put("Uno|4"); if (!Until(2, () => now("dur") == "4") || !Until(6, () => pos() == 4) || now("suena") != "True") return false;
                put("Uno|300"); if (!Until(2, () => now("dur") == "300") || now("alfin") != "True") return false;
                ask("mover", "297"); return Until(4, () => now("suena") == "False") && now("alfin") == "False" && pos() >= 298;
            });
            Test("vídeo: al cambiar de vídeo se olvida el tramo", () => { ask("mover", "20"); ask("tramo", "desde"); put("Dos|200"); return Until(3, () => now("titulo") == "Dos") && now("desde") == "-1"; });
            Test("vídeo: la parada por minutos se pone y se quita", () => ask("parar", "15").Code == 200 && int.Parse(now("parar")) > 890 && ask("parar", "0").Code == 200 && now("parar") == "-1");
            Test("vídeo: sus botones se guardan y funcionan", () =>
            {
                if (!Change(c => { var l = (System.Collections.IList)Program.Items(c, "paginas")[0]["botones"]; var all = new List<object>(); foreach (var x in l) all.Add(x);
                    foreach (var v in new[] { "", "adelante:30", "rapido" }) all.Add(new Dictionary<string, object> { { "texto", "Video " + v }, { "tipo", "video" }, { "valor", v } }); Program.Items(c, "paginas")[0]["botones"] = all; })) return false;
                ask("mover", "10"); string log = Path.Combine(Dir, "control.log");
                return Json.Str(Press("General", "Video ").Data, "video") == "True" && Press("General", "Video adelante:30").Code == 200 && pos() >= 40 && pos() <= 43 && Press("General", "Video rapido").Code == 200 && File.ReadAllText(log).Contains("youtube Shift+Punto");
            });
            Test("vídeo: un botón con un valor malo no se guarda", () => !Change(c => { var one = Program.Items(Program.Items(c, "paginas")[0], "botones")[0]; one["tipo"] = "video"; one["valor"] = "adelante:0"; }));
            Test("vídeo: si el programa no dice cuánto dura, no deja moverlo", () => { put("Directo|0"); return Until(3, () => now("titulo") == "Directo") && now("mover") == "False" && ask("mover", "5").Code == 400 && ask("parar", "-1").Code == 400; });
        }
        finally { File.Delete(film); File.Delete(Path.Combine(Dir, "control.log")); Config(); Save(before); }
    }

    // ---- Buscar en YouTube, con una página de resultados inventada
    static void Searches()
    {
        Console.WriteLine("Buscar en YouTube");
        string page = Path.Combine(Dir, "falso-youtube.html"), log = Path.Combine(Dir, "control.log"), film = Path.Combine(Dir, "falso-media.txt"); File.Delete(log); File.WriteAllText(film, "Uno|300");
        Func<string, string, Answer> ask = (what, v) => Post("/api/youtube/" + what, Json.Write(new Dictionary<string, object> { { "valor", v } }));
        Func<string, string, string> one = (id, more) => "{\"videoRenderer\":{\"videoId\":\"" + id + "\",\"title\":{\"runs\":[{\"text\":\"Gatos \"},{\"text\":\"<b>& más\"}]},\"ownerText\":{\"runs\":[{\"text\":\"Canal\"}]}" + more + "}}";
        Action<string> put = list => File.WriteAllText(page, "<script>var ytInitialData = {\"a\":{\"b\":[" + list + "]}};</script>");
        try
        {
            Test("buscar: título, canal, duración y directos, sin repetidos ni raros", () =>
            {
                put(one("abcdefghij1", ",\"lengthText\":{\"simpleText\":\"2:24\"}") + "," + one("abcdefghij1", "") + "," + one("abc\\\" onload", "") + "," + one("abcdefghij-", ",\"badges\":[{\"metadataBadgeRenderer\":{\"style\":\"BADGE_STYLE_TYPE_LIVE_NOW\"}}]"));
                var l = Program.Items(ask("buscar", " gatos ").Data, "videos");
                return l.Count == 2 && Json.Str(l[0], "titulo") == "Gatos <b>& más" && Json.Str(l[0], "canal") == "Canal" && Json.Str(l[0], "dura") == "2:24" && Json.Str(l[0], "directo") == "False" && Json.Str(l[1], "directo") == "True";
            });
            Test("buscar: como mucho 20, y sin resultados no falla", () => { put(string.Join(",", Enumerable.Range(10, 30).Select(i => one("abcdefghi" + i, "")))); if (Program.Items(ask("buscar", "x").Data, "videos").Count != 20) return false; put(""); var a = ask("buscar", "x"); return a.Code == 200 && a.Body.Contains("[]"); });
            Test("buscar: si YouTube cambia o no hay texto, lo explica", () => { File.WriteAllText(page, "<html>otra cosa</html>"); if (!ask("buscar", "x").Body.Contains("Ver en el PC")) return false; File.WriteAllText(page, "ytInitialData = {roto;</script>"); return ask("buscar", "x").Code == 400 && ask("buscar", "  ").Code == 400; });
            Test("buscar: solo abre vídeos de YouTube", () => { foreach (string bad in new[] { "", "abc", "https://a.cl", "abcdefghij1&x", "abcdefghij1\n", "../../../../" }) if (ask("abrir", bad).Code != 400) return false; return !File.Exists(log) && ask("abrir", "abcdefghij-").Code == 200 && File.ReadAllText(log).Trim() == "abre https://www.youtube.com/watch?v=abcdefghij-"; });
            Test("buscar: «Ver en el PC» abre la búsqueda bien escrita", () => { File.Delete(log); return ask("ver", "niño & \"gato\"").Code == 200 && File.ReadAllText(log).Trim() == "abre https://www.youtube.com/results?search_query=ni%C3%B1o%20%26%20%22gato%22"; });
            Test("buscar: al abrir un vídeo se pausa lo que sonaba", () => { File.WriteAllText(film, "Otro|300"); return Until(4, () => { var d = Get("/api/media").Data; return Json.Str(d, "titulo") == "Otro" && Json.Str(d, "suena") == "True"; }) && ask("abrir", "abcdefghij1").Code == 200 && Until(3, () => Json.Str(Get("/api/media").Data, "suena") == "False"); });
            string saved = Path.Combine(Dir, "youtube.json"); File.Delete(saved);
            Func<string, string, Answer> edit = (what, id) => Post("/api/youtube/lista", Json.Write(new Dictionary<string, object> { { "que", what }, { "video", new Dictionary<string, object> { { "id", id }, { "titulo", "T " + id }, { "otra", "x" } } } }));
            Func<string, string> ids = k => string.Join(" ", Program.Items(Get("/api/youtube").Data, k).Select(x => Json.Str(x, "id").Substring(9)));
            Test("lista: se añade sin repetir, se ordena y se quita", () => { foreach (string n in new[] { "01", "02", "03", "02" }) if (edit("poner", "abcdefghi" + n).Code != 200) return false; if (ids("lista") != "01 02 03") return false; edit("subir", "abcdefghi03"); if (ids("lista") != "01 03 02") return false; edit("subir", "abcdefghi01"); edit("quitar", "abcdefghi03"); return ids("lista") == "01 02"; });
            Test("lista: se reproduce entera, desde uno, y uno solo", () => { Func<string, string> play = id => { File.Delete(log); return edit("tocar", id).Code == 200 ? File.ReadAllText(log).Trim() : ""; }; return play("") == "abre https://www.youtube.com/watch_videos?video_ids=abcdefghi01,abcdefghi02" && play("abcdefghi02") == "abre https://www.youtube.com/watch?v=abcdefghi02" && edit("tocar", "abcdefghi09").Code == 400; });
            Test("lista: los favoritos van aparte y todo queda guardado", () => { edit("favorito", "abcdefghi07"); edit("favorito", "abcdefghi08"); edit("favorito", "abcdefghi07"); if (ids("favoritos") != "08 07" || ids("lista") != "01 02") return false; edit("olvidar", "abcdefghi08"); string t = File.ReadAllText(saved); return ids("favoritos") == "07" && t.Contains("abcdefghi07") && !t.Contains("abcdefghi08") && t.Contains("T abcdefghi01") && !t.Contains("otra"); });
            Test("lista: rechaza lo raro y no pasa de 50", () => { if (edit("poner", "../x").Code != 400 || edit("nada", "abcdefghi01").Code != 400 || Post("/api/youtube/lista", "x").Code != 400) return false; for (int i = 10; i < 58; i++) if (edit("poner", "abcdefghi" + i).Code != 200) return false; return edit("poner", "abcdefghi99").Code == 400 && edit("vaciar", "").Code == 200 && ids("lista") == "" && ids("favoritos") == "07" && edit("tocar", "").Code == 400; });
            File.Delete(saved);
            Test("buscar: hace falta el PIN", () => Ask("POST", "/api/youtube/buscar", "{\"valor\":\"x\"}", new Dictionary<string, string> { { "X-Telefono", Phone } }).Code == 401);
            Test("buscar: su botón se guarda y abre el buscador", () =>
            {
                var before = Config();
                try { return Change(c => { var b = Program.Items(Program.Items(c, "paginas")[0], "botones")[0]; b["texto"] = "Buscar YT"; b["tipo"] = "video"; b["valor"] = "buscar"; }) && Press("General", "Buscar YT").Body.Contains("\"ver\":\"buscar\""); }
                finally { Config(); Save(before); }
            });
        }
        finally { File.Delete(page); File.Delete(film); File.Delete(log); }
    }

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
        // Vídeo que mantiene encendida la pantalla del teléfono, entero y por trozos.
        Func<int, int, string> film = (from, to) =>
        {
            var q = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + Port + "/quieto.mp4"); q.Proxy = null; q.Timeout = 8000;
            if (from >= 0) q.AddRange(from, to);
            using (var w = (HttpWebResponse)q.GetResponse()) using (var ms = new MemoryStream()) { w.GetResponseStream().CopyTo(ms); return (int)w.StatusCode + " " + w.ContentType + " " + ms.Length + " " + w.Headers["Content-Range"]; }
        };
        Test("pantalla encendida: el vídeo llega entero o por trozos", () => { string all = film(-1, 0), size = all.Split(' ')[2]; return all.StartsWith("200 video/mp4 ") && int.Parse(size) > 1000 && film(0, 1) == "206 video/mp4 2 bytes 0-1/" + size && film(10, 99999999) == "206 video/mp4 " + (int.Parse(size) - 10) + " bytes 10-" + (int.Parse(size) - 1) + "/" + size; });
        Test("teclas nuevas: más, menos, por, entre y menú", () => string.Join(",", Keys.Parse("Ctrl+Alt+Tab+NumMas+NumMenos+NumPor+NumEntre+Menu")) == "17,18,9,107,109,106,111,93");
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

    // ---- Marca y asistente
    static void Brands()
    {
        Console.WriteLine("Marca y asistente");
        Func<string, Answer> open = p => Ask("GET", p, null, new Dictionary<string, string>());
        Func<Dictionary<string, object>> mine = () => Json.Obj(Get("/api/botones").Data, "marca");
        Func<string, byte[]> icon = p => { using (var c = new WebClient { Proxy = null }) return c.DownloadData("http://127.0.0.1:" + Port + p); };
        var plain = icon("/icono-192.png"); string png;
        using (var b = new System.Drawing.Bitmap(300, 100)) using (var g = System.Drawing.Graphics.FromImage(b)) using (var ms = new MemoryStream()) { g.Clear(System.Drawing.Color.Orange); b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()); }
        string logo = Json.Str(Editor("POST", "imagen", png).Data, "nombre");
        Func<string, bool> put = t => Change(c => { if (t == null) c.Remove("marca"); else c["marca"] = Json.Parse(t); });
        Test("sin marca, el teléfono no recibe ninguna", () => mine() == null);
        Test("la marca llega con su logo", () => put("{\"nombre\":\"Estudio \\\"Norte\\\"\",\"color\":\"#ff9f43\",\"logo\":\"" + logo + "\"}") && Json.Str(mine(), "nombre") == "Estudio \"Norte\"" && Json.Str(mine(), "logo") == png && Json.Str(mine(), "color") == "#ff9f43");
        Test("el icono del teléfono no cambia si no se pide", () => Json.Str(open("/manifest.webmanifest").Data, "name") == "MiDeck" && Convert.ToBase64String(icon("/icono-192.png")) == Convert.ToBase64String(plain));
        Test("y si se pide, lleva el nombre y el logo", () =>
        {
            if (!put("{\"nombre\":\"Estudio \\\"Norte\\\"\",\"logo\":\"" + logo + "\",\"icono\":true}") || Json.Str(open("/manifest.webmanifest").Data, "short_name") != "Estudio \"Norte\"") return false;
            using (var ms = new MemoryStream(icon("/icono-192.png"))) using (var b = new System.Drawing.Bitmap(ms)) return b.Width == 192 && b.GetPixel(96, 96).R > 240 && b.GetPixel(5, 96).R < 40 && b.GetPixel(96, 20).R < 40;
        });
        Test("rechaza una marca mal escrita", () => !put("{\"nombre\":\"" + new string('x', 31) + "\"}") && !put("{\"color\":\"rojo\"}") && !put("{\"logo\":\"../pin\"}"));
        Test("al quitarla, todo vuelve a ser como antes", () => put(null) && mine() == null && Convert.ToBase64String(icon("/icono-192.png")) == Convert.ToBase64String(plain));
        Test("asistente: da la dirección, el PIN y el código QR", () => { var d = Editor("GET", "bienvenida", null).Data; return Json.Str(d, "pin") == "123456" && Json.Str(d, "direccion").StartsWith("http://") && Json.Str(d, "qr").StartsWith("data:image/png;base64,") && Json.Str(d, "obs") == "False"; });
        Test("asistente: solo desde el editor de este PC", () => Get("/api/editor/bienvenida").Code == 403 && Editor("POST", "bienvenida", "otra").Code == 400);
    }

    // ---- Permisos por teléfono y diagnóstico
    static void PhoneRights()
    {
        Console.WriteLine("Permisos y diagnóstico");
        var him = new Dictionary<string, string> { { "X-Pin", "123456" }, { "X-Telefono", Other } };
        string id; using (var h = SHA256.Create()) id = BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(Other))).Replace("-", "").ToLowerInvariant();
        Func<string, string, bool, bool> set = (pages, name, sound) => Editor("POST", "telefonos", "{\"id\":\"" + id + "\",\"nombre\":\"" + name + "\",\"todo\":" + (pages == null ? "true" : "false") + ",\"paginas\":[" + pages + "],\"sonido\":" + (sound ? "true" : "false") + "}").Code == 200;
        Func<string, string, string, int> ask = (how, path, body) => Ask(how, path, body, him).Code;
        Func<string> names = () => string.Join(",", Program.Items(Ask("GET", "/api/botones", null, him).Data, "paginas").ConvertAll(p => Json.Str(p, "nombre")).ToArray());
        Change(c => c["favoritos"] = "no");
        string all = PageNames(), before = Json.Str(Ask("GET", "/api/botones", null, him).Data, "version"); int one = IdOf("General", "Cuenta 1"), two = IdOf("Directo", "Empezar"), deep = IdOf("Mas", "Cuenta 6");
        Func<string> count = () => Json.Str(Json.Obj(Json.Obj(Get("/api/estado").Data, "datos"), one.ToString()), "v");
        Test("sin límites, el teléfono lo ve todo", () => names() == all && Json.Str(Ask("GET", "/api/botones", null, him).Data, "limitado") == "False");
        Test("limitado, solo ve sus páginas", () => set("\"Directo\"", "Cámara 2", false) && names() == "Directo" && PageNames() == all);
        Test("y el teléfono se entera al momento", () => Json.Str(Ask("GET", "/api/estado", null, him).Data, "version") != before && Json.Str(Get("/api/estado").Data, "version") == before);
        Test("sus botones conservan el número", () => Json.Str(Program.Items(Program.Items(Ask("GET", "/api/botones", null, him).Data, "paginas")[0], "botones")[4], "id") == two.ToString());
        Test("no puede pulsar los de otra página", () => { string was = count(); int a = ask("POST", "/api/pulsar/" + one, ""), b = ask("POST", "/api/pulsar/" + one + "/largo", ""), c = ask("POST", "/api/contador", "{\"clave\":\"prueba01\",\"accion\":\"mas\"}"); return a == 400 && b == 400 && c == 400 && count() == was; });
        Test("ni leer lo que muestran", () => { var d = Ask("GET", "/api/estado", null, him).Data; return Json.Obj(d, "datos").Count == 0 && Json.Str(d, "media") == ""; });
        Test("ni el volumen, la música, YouTube o las versiones", () => ask("POST", "/api/volumen/10", "") == 400 && ask("POST", "/api/silencio", "") == 400 && ask("GET", "/api/mezcla", null) == 400 && ask("GET", "/api/media", null) == 400 && ask("GET", "/api/youtube", null) == 400 && ask("POST", "/api/version/instalar", "") == 400);
        Test("ni ningún panel, ni una ruta desconocida", () => { foreach (string p in new[] { "obs", "atem", "control", "ventanas", "intercom", "presentador", "mensaje", "luz", "revisar", "ndi", "escaleta/x", "rotulos/x", "marcador/x", "loquesea" }) if (ask("GET", "/api/" + p, null) != 400) return false; return ask("POST", "/api/enviar/traer", "") == 400 && ask("POST", "/api/nota", "{\"titulo\":\"x\"}") == 400 && ask("POST", "/api/chat", "{\"canal\":\"x\"}") == 400; });
        Test("ni el ratón, el mando, la voz, la pantalla o el vídeo", () => { foreach (string p in new[] { "raton", "mando", "midi", "obs/sonido", "puesto", "voz", "ndi/vivo" }) using (var s = new Seat(Port, "/api/" + p, "{\"pin\":\"123456\",\"telefono\":\"" + Other + "\",\"pantalla\":\"1\"}", false)) if (!Until(3, () => s["error"].Contains("no tiene permiso"))) return false; return true; });
        Test("con música permitida, sí", () => set("\"Directo\"", "Cámara 2", true) && ask("GET", "/api/media", null) == 200 && ask("GET", "/api/youtube", null) == 200 && ask("POST", "/api/pulsar/" + one, "") == 400);
        Test("con una página van sus carpetas", () => set("\"General\"", "Cámara 2", false) && names() == "General,Mas" && ask("POST", "/api/pulsar/" + deep, "") == 200 && ask("POST", "/api/contador", "{\"clave\":\"prueba01\",\"accion\":\"ver\"}") == 200 && ask("POST", "/api/pulsar/" + two, "") == 400);
        Test("las carpetas llevan a su sitio", () => { var l = Program.Items(Ask("GET", "/api/botones", null, him).Data, "paginas"); return Json.Str(Program.Items(l[0], "botones").Find(b => Json.Str(b, "texto") == "Mas"), "carpeta") == "1" && Json.Str(l[1], "padre") == "0" && Json.Str(l[0], "padre") == "-1"; });
        Test("al cambiar el nombre de una página, la conserva", () => Change(c => ((dynamic)c["paginas"])[1]["nombre"] = "Plató") && set("\"Plató\"", "Cámara 2", false) && Change(c => ((dynamic)c["paginas"])[1]["nombre"] = "Directo") && names() == "Directo");
        Test("si su página ya no existe, no ve ninguna otra", () => set("\"No existe\"", "Cámara 2", false) && names() == "Sin páginas" && ask("POST", "/api/pulsar/" + one, "") == 400);
        Test("no se guarda sin páginas ni sin nombre", () => !set("", "Cámara 2", false) && !set("\"Directo\"", "", false));
        Test("un teléfono no puede cambiar permisos", () => Ask("GET", "/api/editor/telefonos", null, him).Code == 403 && Ask("POST", "/api/editor/telefonos", "{\"id\":\"" + id + "\",\"todo\":true,\"nombre\":\"x\"}", him).Code == 403);
        Test("se guardan en telefonos.json", () => { string f = File.ReadAllText(Path.Combine(Dir, "telefonos.json"), Encoding.UTF8); return f.Contains("No existe") && f.Contains("mara 2"); });
        Func<string, int> job = f => Editor("POST", "telefonos", "{\"id\":\"" + id + "\",\"funcion\":\"" + f + "\"}").Code;
        Func<string> tools = () => string.Join(",", Program.Items(Program.Items(Ask("GET", "/api/botones", null, him).Data, "paginas")[0], "botones").ConvertAll(b => Json.Str(b, "texto")).ToArray());
        Func<string, bool> enters = p => { using (var s = new Seat(Port, "/api/" + p, "{\"pin\":\"123456\",\"telefono\":\"" + Other + "\",\"camara\":\"equipo\"}", false)) return Until(3, () => s.Now.Count > 0) && s["error"] == ""; };
        Test("función: camarógrafo trae sus herramientas y abre su puesto, sin preparar páginas", () => { if (job("camara") != 200) return false; var d = Ask("GET", "/api/botones", null, him).Data; return names() == "Camarógrafo" && tools() == "Mi cámara,Luz de cámara,Mensajes" && Json.Str(d, "funcion") == "camara" && Json.Str(d, "abrir") == "puesto" && PageNames() == all; });
        Test("función: sus botones funcionan y conservan el número de los demás", () => { var b = Program.Items(Program.Items(Ask("GET", "/api/botones", null, him).Data, "paginas")[0], "botones")[0]; return Ask("POST", "/api/pulsar/" + Json.Str(b, "id"), "", him).Body.Contains("puesto") && Post("/api/pulsar/" + Json.Str(b, "id"), "").Code == 400 && ask("POST", "/api/pulsar/" + one, "") == 400 && ask("GET", "/api/estado", null) == 200 && IdOf("General", "Cuenta 1") == one; });
        Test("función: el camarógrafo entra en su puesto y en nada más", () => { if (!enters("puesto") || enters("voz") || enters("raton")) return false; foreach (string p in new[] { "obs", "atem", "control", "intercom", "presentador", "mensaje", "media", "youtube" }) if (ask("GET", "/api/" + p, null) != 400) return false; return ask("GET", "/api/luz", null) == 200; });
        Test("función: dirección tiene intercom y paneles, pero no el PC", () => job("direccion") == 200 && tools() == "Intercom,OBS,ATEM,Mensaje,Comprobar,Mensajes" && ask("GET", "/api/intercom", null) == 200 && ask("GET", "/api/revisar", null) == 200 && enters("voz") && !enters("raton") && ask("GET", "/api/control", null) == 400 && ask("POST", "/api/volumen/10", "") == 400);
        Test("función: presentador y sonido abren lo suyo", () => job("presentador") == 200 && ask("GET", "/api/presentador", null) == 200 && ask("GET", "/api/intercom", null) == 400 && job("equipo") == 200 && Json.Str(Ask("GET", "/api/botones", null, him).Data, "abrir") == "equipo" && enters("puesto") && ask("GET", "/api/presentador", null) == 400);
        Test("función: se guarda, cambia la versión del panel y rechaza una inventada", () => { string v = Json.Str(Ask("GET", "/api/estado", null, him).Data, "version"); return job("jefe") == 400 && job("camara") == 200 && Json.Str(Ask("GET", "/api/estado", null, him).Data, "version") != v && File.ReadAllText(Path.Combine(Dir, "telefonos.json"), Encoding.UTF8).Contains("\"funcion\":\"camara\""); });
        Test("función: al leer otra vez el archivo la conserva", () => { Phones.Load(); List<string> p; bool s; return Phones.RoleOf(id) != null && Phones.RoleOf(id).Id == "camara" && Phones.Limited(id, out p, out s) && p.Count == 0 && !s; });
        Test("función: cambiar solo el nombre no la toca", () => Editor("POST", "telefonos", "{\"id\":\"" + id + "\",\"nombre\":\"Ana\"}").Code == 200 && names() == "Camarógrafo" && Editor("GET", "telefonos", null).Body.Contains("\"nombre\":\"Ana\""));
        Test("función: se puede volver a páginas elegidas", () => set("\"Directo\"", "Ana", false) && names() == "Directo" && Json.Str(Ask("GET", "/api/botones", null, him).Data, "funcion") == "");
        Test("al quitar los límites, vuelve a verlo todo", () => set(null, "Otro", false) && names() == all && !File.ReadAllText(Path.Combine(Dir, "telefonos.json")).Contains("paginas"));
        var got = Editor("GET", "diagnostico", null).Data; Func<string, Dictionary<string, object>> row = n => Program.Items(got, "filas").Find(f => Json.Str(f, "nombre") == n);
        Test("diagnóstico: encuentra el botón que abre algo que no está", () => Json.Str(row("Botones"), "estado") == "mal" && Json.Str(row("Botones"), "texto").Contains("«Mal»") && Json.Str(row("Botones"), "arreglo") != "");
        Test("diagnóstico: ve los teléfonos conectados y OBS cerrado", () => Json.Str(row("Teléfonos"), "estado") == "bien" && Json.Str(row("OBS"), "estado") == "ojo");
        Test("diagnóstico: el informe no lleva el PIN ni la contraseña", () => { string t = Json.Str(got, "informe"); return t.Contains("Diagnóstico:") && !t.Contains("123456") && !t.Contains("clave-de-prueba"); });
    }

    static void WithObs()
    {
        Console.WriteLine("OBS");
        Test("sin OBS, sus botones avisan", () => Press("Directo", "Juego").Code == 400);
        Test("la comprobación se niega sin su botón", () => Get("/api/revisar").Code == 400);
        var obs = new FakeObs(ObsPort, "clave-de-prueba");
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
        Test("comprobación: ve el micrófono silenciado y el espacio", () => row("Micrófono") == "mal" && row("Escena") == "bien" && row("Teléfonos") == "bien" && row("Espacio para grabar") == "bien" && row("ATEM") == "");
        Test("comprobación: ve el disco lleno y la escena vacía", () => { obs.Free = 2000; obs.Empty = true; bool ok = row("Espacio para grabar") == "mal" && row("Escena") == "mal"; obs.Free = 200000; obs.Empty = false; return ok; });

        Test("comprobación: puede empezar el directo", () => Post("/api/revisar", "{\"que\":\"directo\"}").Code == 200 && obs.Live && Post("/api/revisar", "{\"que\":\"parar\"}").Code == 400);
        Test("se guardan acciones que dependen de OBS", () => Change(c => c["automaticas"] = Json.Parse("{\"l\":[" +
            "{\"id\":\"a1\",\"activa\":true,\"cuando\":\"graba\",\"tipo\":\"avisos\"},{\"id\":\"a2\",\"activa\":true,\"cuando\":\"nograba\",\"tipo\":\"avisossi\"}," +
            "{\"id\":\"a3\",\"activa\":true,\"cuando\":\"escenaobs\",\"escena\":\"Cámara\",\"tipo\":\"escena\",\"valor\":\"Final\"},{\"id\":\"a4\",\"activa\":false,\"cuando\":\"graba\",\"tipo\":\"escena\",\"valor\":\"Final\"}]}")["l"]));
        Func<string> log = () => { string f = Path.Combine(Dir, "control.log"); return Peek(f).Replace("\r\n", " ").Trim(); };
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
        Change(c => c["automaticas"] = new object[0]); obs.Scene = "Juego";

        Func<string, Answer> run = v => Editor("POST", "probar", "{\"tipo\":\"obs\",\"valor\":" + Json.Write(v) + "}");
        Test("vídeo: empieza, se pausa y sigue", () => run("video:Intro").Code == 200 && obs.Media == "RESTART" && run("video:Intro").Code == 200 && obs.Media == "PAUSE" && run("video:Intro").Code == 200 && obs.Media == "PLAY");
        Test("vídeo: desde el principio y parar", () => run("reiniciar:Intro").Code == 200 && obs.Media == "RESTART" && run("pararvideo:Intro").Code == 200 && obs.Media == "STOP" && run("video:No existe").Code == 400);
        Test("texto: lo pone, con flechas y saltos de línea", () => run("texto:Rótulo \u2192 Ana \u2192 Luis\n\"Hola\"").Code == 200 && obs.Text == "Ana \u2192 Luis\n\"Hola\"" && run("texto:Rótulo \u2192 ").Code == 200 && obs.Text == "");
        Test("filtro: se enciende y se apaga", () => run("filtro:Cámara \u2192 Desenfoque").Code == 200 && obs.FilterOn && run("filtro:Cámara \u2192 Desenfoque").Code == 200 && !obs.FilterOn && run("filtro:Cámara \u2192 Otro").Code == 400);
        Test("gráficos: se añaden a todas las escenas con el tamaño de OBS, y no se repiten", () =>
        {
            var a = Editor("POST", "graficos", "{\"escena\":\"\"}").Data; var b = Editor("POST", "graficos", "{\"escena\":\"\"}").Data;
            return Json.Str(a, "n") == "3" && Json.Str(b, "n") == "0" && obs.Placed.Count == 3 && obs.Url == "http://127.0.0.1:" + Port + "/grafico" && obs.Wide == "1280" && Editor("POST", "graficos", "{\"escena\":\"Nada\"}").Code == 400;
        });
        Test("gráficos: el editor sabe si OBS los tiene cargados", () => { bool off = Json.Str(Editor("GET", "graficos", null).Data, "visto") == "False"; Get("/grafico/estado"); return off && Json.Str(Editor("GET", "graficos", null).Data, "visto") == "True"; });
        Test("página web: se recarga", () => run("recargar:Alertas").Code == 200 && obs.Reloads == 1);
        Test("captura: va a la carpeta de grabaciones", () => run("captura").Code == 200 && Regex.IsMatch(obs.Shot, "^D:/Vídeos/Captura \\d{4}-\\d\\d-\\d\\d \\d\\d\\.\\d\\d\\.\\d\\d\\.png$"));
        obs.Logo = false;
        Test("elemento un rato: aparece y se oculta solo", () => run("mostrar:Logo \u2192 2").Code == 200 && obs.Logo && !Until(1, () => !obs.Logo) && Until(3, () => !obs.Logo));
        Test("elemento un rato: otro toque lo oculta ya, y el siguiente cuenta de nuevo", () => { run("mostrar:Logo \u2192 2"); run("mostrar:Logo \u2192 2"); if (obs.Logo) return false; Thread.Sleep(1000); run("mostrar:Logo \u2192 2"); Thread.Sleep(1400); return obs.Logo && Until(2, () => !obs.Logo); });
        Test("el editor recibe los vídeos, textos, filtros y páginas", () => { string b = Editor("GET", "obs", null).Body; var d = Json.Parse(b); return Json.Write(d["videos"]) == "[\"Intro\"]" && Json.Write(d["textos"]) == "[\"Rótulo\"]" && Json.Write(d["web"]) == "[\"Alertas\"]" && ((System.Collections.IList)d["filtros"]).Contains("Cámara \u2192 Desenfoque"); });

        Func<string, string> lit = n => { foreach (Dictionary<string, object> f in (System.Collections.IList)Get("/api/luz").Data["escenas"]) if (Json.Str(f, "id") == "obs:" + n) return Json.Str(f, "luz"); return "falta"; };
        Action<string, string, string> add = (text, type, value) => Change(c => { var l = new List<object>(Program.Items(((dynamic)c["paginas"])[0], "botones").ToArray()); l.Add(new Dictionary<string, object> { { "texto", text }, { "tipo", type }, { "valor", value } }); ((dynamic)c["paginas"])[0]["botones"] = l; });
        string hi = "{\"pin\":\"123456\",\"telefono\":\"" + Phone + "\"", me = hi + ",\"camara\":\"obs:Cámara\"}";
        Test("la luz de cámara pide antes su botón, también para la imagen", () => { using (var b = new Seat(Port, "/api/ndi/vivo", hi + ",\"programa\":\"si\"}", true)) return Get("/api/luz").Code == 400 && Until(3, () => b["error"].Contains("luz de cámara")); });
        add("LuzObs", "luz", "");
        Test("luz de cámara: recibe la imagen final de OBS", () => { using (var b = new Seat(Port, "/api/ndi/vivo", hi + ",\"programa\":\"si\"}", true)) return Until(4, () => b.Frame == obs.Scene); });
        obs.Studio = true; obs.Scene = "Juego"; obs.Preview = "Final";
        Test("luz de cámara con OBS: roja en la escena al aire, verde en la preparada", () => Until(5, () => lit("Juego") == "aire" && lit("Final") == "previo" && lit("Cámara") == ""));
        obs.Studio = false; obs.Scene = "Cámara";
        Test("luz de cámara con OBS: cambia con la escena", () => Until(5, () => lit("Cámara") == "aire" && lit("Juego") == "" && lit("Final") == ""));
        Test("el puesto de cámara y el intercom piden antes su botón", () => { using (var a = new Seat(Port, "/api/puesto", me, false)) return Get("/api/intercom").Code == 400 && Until(3, () => a["error"].Contains("puesto de cámara")); });
        add("Puesto", "puesto", ""); add("Intercom", "intercom", "");
        Test("el puesto y el intercom se abren desde su botón, y no caben en una macro", () => Press("General", "Puesto").Body.Contains("puesto") && Press("General", "Intercom").Body.Contains("intercom") && !Change(c => ((dynamic)c["paginas"])[0]["botones"][0] = new Dictionary<string, object> { { "texto", "M" }, { "tipo", "macro" }, { "valor", new[] { "intercom:" } } }));
        Test("puesto: sin el PIN no entra", () => { using (var a = new Seat(Port, "/api/puesto", me.Replace("123456", "000000"), false)) return Until(3, () => a["code"] == "401") && a["camara"] == ""; });
        Test("intercom: sin puestos abiertos lo dice", () => Post("/api/intercom/mensaje", "{\"a\":0,\"texto\":\"Hola\"}").Body.Contains("ningún puesto"));
        using (var seat = new Seat(Port, "/api/puesto", me, false))
        {
            Func<Dictionary<string, object>> seatRow = () => { var l = (System.Collections.IList)Get("/api/intercom").Data["puestos"]; foreach (Dictionary<string, object> p in l) if (!Json.Str(p, "nombre").StartsWith("Luis") && Json.Str(p, "nombre") != "Equipo") return p; return null; };
            Func<int> who = () => int.Parse(Json.Str(seatRow(), "id"));
            long clock = 1; Func<bool, int, Answer> talk = (on, to) => Post("/api/intercom/voz", "{\"on\":" + (on ? "true" : "false") + ",\"a\":" + to + ",\"t\":" + (++clock) + "}");
            Test("puesto: roja al aire y apagada al cambiar de escena", () => { bool a = Until(5, () => seat["luz"] == "aire" && seat["nombre"] == "Cámara"); obs.Scene = "Juego"; bool b = Until(5, () => seat["luz"] == ""); return a && b; });
            Test("puesto: puede cambiar de cámara", () => { seat.Send("cobs:Juego"); return Until(3, () => seat["nombre"] == "Juego" && seat["luz"] == "aire") && Json.Str(seatRow(), "nombre") == "Juego"; });
            Test("intercom: el aviso llega, y al tocarlo consta como visto", () => Post("/api/intercom/mensaje", "{\"a\":" + who() + ",\"texto\":\"Primer plano\"}").Code == 200 && Until(3, () => seat["mensaje"] == "Primer plano") && Json.Str(seatRow(), "visto") == "False" && Sent(seat, "v" + seat["n"]) && Until(3, () => seat["mensaje"] == "" && Json.Str(seatRow(), "visto") == "True"));
            Test("intercom: tocar un aviso antiguo no da por visto el nuevo", () => { string old = seat["n"]; Post("/api/intercom/mensaje", "{\"a\":0,\"texto\":\"Enfoca\"}"); seat.Send("v" + old); Thread.Sleep(400); return seat["mensaje"] == "Enfoca" && Post("/api/intercom/mensaje", "{\"a\":0,\"texto\":\"\"}").Code == 200 && Until(3, () => seat["mensaje"] == ""); });
            Test("puesto: pedir ayuda enciende el botón del intercom hasta que se atiende", () => { seat.Send("rayuda"); bool a = Until(3, () => Json.Str(seatRow(), "respuesta") == "ayuda" && Lit("General", "Intercom")); Post("/api/intercom/atender", "{\"a\":" + who() + "}"); return a && Until(3, () => seat["respuesta"] == "" && !Lit("General", "Intercom")); });
            Test("puesto: el nombre de quien lleva la cámara sale en el intercom", () => { seat.Send("m Ana "); bool a = Until(3, () => Json.Str(seatRow(), "nombre") == "Ana, Juego"); seat.Send("m"); return a && Until(3, () => Json.Str(seatRow(), "nombre") == "Juego"); });
            Func<string> left = () => Json.Str(Get("/api/intercom").Data, "cuenta");
            Test("cuenta atrás: baja en el teléfono hasta cero y desaparece", () => { var saw = new List<string>(); Post("/api/intercom/cuenta", "{\"a\":0,\"segundos\":2}"); bool end = Until(6, () => { string n = seat["cuenta"]; if (saw.Count == 0 || saw[saw.Count - 1] != n) saw.Add(n); return saw.Count > 2 && n == "-1"; }); return end && string.Join(",", saw.ToArray()).EndsWith("2,1,0,-1") && left() == "-1"; });
            Test("cuenta atrás: se puede parar, y rechaza tiempos sin sentido", () => { Post("/api/intercom/cuenta", "{\"a\":" + who() + ",\"segundos\":30}"); bool a = Until(2, () => seat["cuenta"] == "30" || seat["cuenta"] == "29"); Post("/api/intercom/cuenta", "{\"a\":0,\"segundos\":0}"); return a && Until(2, () => seat["cuenta"] == "-1") && Post("/api/intercom/cuenta", "{\"a\":0,\"segundos\":99}").Code == 400 && Post("/api/intercom/cuenta", "{\"a\":9999,\"segundos\":5}").Code == 400; });
            Test("intercom: usa tus frases, y sin ellas las de siempre", () =>
            {
                Func<string, bool> put = v => Change(c => { foreach (var b in Program.Items(((dynamic)c["paginas"])[0], "botones")) if (Json.Str(b, "tipo") == "intercom") b["valor"] = v; });
                Func<string> list = () => Json.Write(Get("/api/intercom").Data["frases"]);
                bool a = list().Contains("Primer plano") && put("\nGira ya\nMás luz") && list() == "[\"Gira ya\",\"Más luz\"]" && !put("\n" + new string('a', 81)) && !put("cualquiera\nHola"); return put("") && a && list().Contains("Primer plano");
            });
            Test("editor: la prueba del micrófono da su nivel, no llega a los puestos y se cierra", () => { long t = 0; int n = seat.Bytes; Func<string, Dictionary<string, object>> mic = on => Editor("POST", "microfono", "{\"id\":\"\",\"on\":" + on + ",\"t\":" + (++t) + "}").Data; bool a = Until(3, () => int.Parse(Json.Str(mic("true"), "nivel")) > 10); mic("false"); return a && seat.Bytes == n && seat["habla"] == "False" && Until(1, () => Json.Str(Get("/api/intercom").Data, "habla") == "False"); });
            Test("voz: llega al puesto y se corta sola si el teléfono deja de pedirla", () => { bool a = talk(true, 0).Code == 200 && Until(3, () => seat.Bytes > 10000 && seat.Top > 5000 && seat["habla"] == "True"); bool b = Until(4, () => seat["habla"] == "False"); int n = seat.Bytes; Thread.Sleep(500); return a && b && seat.Bytes == n && Json.Str(Get("/api/intercom").Data, "habla") == "False"; });
            Test("voz: al soltar se corta en menos de un segundo", () => { talk(true, who()); bool a = Until(3, () => seat["habla"] == "True"); talk(false, 0); return a && Until(1, () => Json.Str(Get("/api/intercom").Data, "habla") == "False"); });
            Test("voz: una petición atrasada no vuelve a abrir el micrófono", () => { clock -= 2; talk(true, 0); clock += 2; Thread.Sleep(300); return Json.Str(Get("/api/intercom").Data, "habla") == "False"; });
            Test("prueba de voz: quien dirige ve quién tiene micrófono y sonido", () => { Func<string, string, bool> has = (m, o) => { foreach (var p in Program.Items(Get("/api/intercom").Data, "puestos")) if (Json.Str(p, "aqui") == "True" && Json.Str(p, "micro") == m && Json.Str(p, "oye") == o) return true; return false; }; bool none = has("0", "False"); seat.Send("s21"); bool ok = Until(2, () => has("2", "True")); seat.Send("s99"); Thread.Sleep(200); bool kept = has("2", "True"); seat.Send("s00"); return none && ok && kept && Until(2, () => has("0", "False")); });
            Test("voz: si se habla a otra cámara, esta no lo oye", () => { int n = seat.Bytes; talk(true, 9999); Thread.Sleep(500); bool a = Json.Str(Get("/api/intercom").Data, "habla") == "True"; talk(false, 0); return a && seat.Bytes == n && seat["habla"] == "False" && Until(2, () => Json.Str(Get("/api/intercom").Data, "habla") == "False"); });
            Test("intercom: avisa si OBS emite con el micrófono abierto", () => { bool quiet = false; try { quiet = Audio.Muted(true); } catch (Exception) { } obs.Muted = false; obs.Live = true; bool a = quiet || Until(6, () => Json.Str(Get("/api/intercom").Data, "aire") == "True"); obs.Live = false; return a && Until(6, () => Json.Str(Get("/api/intercom").Data, "aire") == "False"); });
            // Voz de ida y vuelta: cada uno oye a los demás y no a sí mismo.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; ServicePointManager.ServerCertificateValidationCallback = delegate { return true; };
            using (var boss = new Seat(Port, "/api/voz", hi + "}", false))
            using (var sound = new Seat(Port, "/api/puesto", hi.Replace(Phone, Other) + ",\"camara\":\"equipo\",\"nombre\":\"Luis\"}", false, true))
            {
                Func<string, Dictionary<string, object>> rowOf = n => { foreach (Dictionary<string, object> p in (System.Collections.IList)Get("/api/intercom").Data["puestos"]) if (Json.Str(p, "nombre").StartsWith(n)) return p; return null; };
                Test("conexión cifrada: el puesto entra por el mismo puerto, y también sin cámara", () => Until(5, () => sound["camara"] == "equipo" && rowOf("Luis") != null && Json.Str(rowOf("Luis"), "nombre") == "Luis, Equipo") && Until(3, () => boss["voz"] == "" && seat["voz"] == ""));
                Test("conexión cifrada: la página y las órdenes también funcionan", () => { using (var c = new WebClient { Proxy = null }) { c.Headers["X-Pin"] = "123456"; c.Headers["X-Telefono"] = Phone; return c.DownloadString("https://127.0.0.1:" + Port + "/").Contains("MiDeck") && c.DownloadString("https://127.0.0.1:" + Port + "/api/estado").Contains("activos"); } });
                Test("voz: lo que dice uno del equipo lo oyen las cámaras y quien dirige, y él no", () => { boss.Top = seat.Top = sound.Top = 0; sound.Speak(12000, 12); return Until(3, () => boss.Top > 11000 && seat.Top > 11000) && sound.Top == 0; });
                Test("voz: se ve quién habla, y deja de verse al callar", () => { sound.Speak(12000, 5); bool a = Until(1, () => seat["voz"] == "Luis" && boss["voz"] == "Luis"); return a && sound["voz"] == "" && Until(2, () => seat["voz"] == "" && boss["voz"] == ""); });
                Test("voz: dos personas a la vez llegan separadas", () => { seat.From.Clear(); boss.From.Clear(); var t = new Thread(() => sound.Speak(9000, 10)); t.Start(); seat.Speak(7000, 10); t.Join(); return Until(2, () => boss.From.Count == 2) && seat.From.Count == 1; });
                Test("voz: quien dirige puede hablar solo a uno", () => { int luis = int.Parse(Json.Str(rowOf("Luis"), "id")); boss.Send("t" + luis); Thread.Sleep(200); seat.Top = sound.Top = 0; boss.Speak(12000, 8); bool a = Until(2, () => sound.Top > 11000) && seat.Top == 0; boss.Send("t0"); Thread.Sleep(200); boss.Speak(12000, 8); return a && Until(2, () => seat.Top > 11000); });
                Test("voz: quien dirige puede hablar solo a las cámaras o solo al resto", () => { boss.Send("t-2"); Thread.Sleep(200); seat.Top = sound.Top = 0; boss.Speak(12000, 8); bool a = Until(2, () => seat.Top > 11000) && sound.Top == 0; Thread.Sleep(700); boss.Send("t-3"); Thread.Sleep(200); seat.Top = sound.Top = 0; boss.Speak(12000, 8); a = a && Until(2, () => sound.Top > 11000) && seat.Top == 0; boss.Send("t0"); return a; });
                Test("voz: un puesto puede hablar solo con dirección", () => { sound.Send("t-4"); Thread.Sleep(900); boss.Top = seat.Top = 0; sound.Speak(12000, 8); bool a = Until(1, () => boss.Top > 11000 && boss["voz"] == "Luis") && seat.Top == 0 && seat["voz"] == ""; sound.Send("t0"); Thread.Sleep(200); sound.Speak(12000, 8); return a && Until(2, () => seat.Top > 11000); });
                Test("voz: el teléfono sabe cuándo habla dirección, para bajar las demás voces", () => { Func<Seat, int> n = x => { var l = x.Now["jefes"] as System.Collections.ICollection; return l == null ? -1 : l.Count; }; object[] none = { n(seat), n(boss) }; boss.Speak(12000, 5); bool a = Until(1, () => n(seat) == 1 && n(sound) == 1) && n(boss) == 0; return a && (int)none[0] == 0 && Until(2, () => n(seat) == 0); });
                Test("llamar: suena solo en los puestos elegidos, y el que ya no está da error", () => { int s0 = int.Parse(seat["llama"]), l0 = int.Parse(sound["llama"]); bool a = Post("/api/intercom/llamar", "{\"a\":-2}").Code == 200 && Until(2, () => int.Parse(seat["llama"]) == s0 + 1) && int.Parse(sound["llama"]) == l0; return a && Post("/api/intercom/llamar", "{\"a\":0}").Code == 200 && Until(2, () => int.Parse(sound["llama"]) == l0 + 1) && Post("/api/intercom/llamar", "{\"a\":9999}").Code == 400; });
                Test("cerrar micros: se ve quién lo ha dejado abierto y se cierra desde dirección", () => { sound.Send("s211"); bool a = Until(2, () => Json.Str(rowOf("Luis"), "abierto") == "True"); int c = int.Parse(sound["calla"]); Post("/api/intercom/callar", "{\"a\":" + Json.Str(rowOf("Luis"), "id") + "}"); return a && Until(2, () => int.Parse(sound["calla"]) == c + 1) && Json.Str(rowOf("Luis"), "abierto") == "False"; });
                Test("avisos: también a un grupo", () => { Post("/api/intercom/mensaje", "{\"a\":-3,\"texto\":\"Sonido\"}"); bool a = Until(2, () => sound["mensaje"] == "Sonido") && seat["mensaje"] == ""; Post("/api/intercom/mensaje", "{\"a\":0,\"texto\":\"\"}"); return a; });
                Test("voz comprimida: ocupa la cuarta parte y se oye igual", () => { var pcm = new byte[1920]; for (int i = 0; i < 960; i++) BitConverter.GetBytes((short)(8000 * Math.Sin(i / 9.0) + 2000 * Math.Sin(i / 2.7))).CopyTo(pcm, i * 2); var d = Adpcm.Encode(pcm); var o = Adpcm.Decode(d); double s = 0, e = 0; for (int i = 0; i < 1920; i += 2) { double x = BitConverter.ToInt16(pcm, i), y = BitConverter.ToInt16(o, i); s += x * x; e += (x - y) * (x - y); } return d.Length == 484 && o.Length == 1920 && s / e > 300; });
                Test("voz comprimida: llega así a quien la pide, y entera a los demás", () =>
                {
                    using (var tight = new Seat(Port, "/api/voz", hi + ",\"voz\":\"4\"}", false))
                    {
                        Thread.Sleep(400); tight.Big = seat.Big = 0; seat.Top = boss.Top = 0; sound.Speak(12000, 6);
                        bool a = Until(2, () => tight.Big == 486 && seat.Big == 1922 && seat.Top > 11000);
                        Thread.Sleep(700); seat.Top = 0; var pcm = new byte[1920]; for (int i = 0; i < 960; i++) BitConverter.GetBytes((short)12000).CopyTo(pcm, i * 2);
                        for (int i = 0; i < 6; i++) tight.Raw(Adpcm.Encode(pcm)); tight.Raw(new byte[] { 1, 2, 3 });
                        return a && Until(2, () => seat.Top > 11000 && seat.Top < 13000 && seat.Big == 1922);
                    }
                });
                Test("voz: el micrófono del PC no vuelve al teléfono que lo usa", () => { boss.Top = sound.Top = 0; talk(true, 0); bool a = Until(3, () => sound.Top > 5000); talk(false, 0); return a && boss.Top == 0; });
            }
            Test("conexión cifrada: el certificado se conserva y no lleva datos del PC", () => { var c = new System.Security.Cryptography.X509Certificates.X509Certificate2(File.ReadAllBytes(Path.Combine(Dir, "seguro.pfx")), ""); return c.Subject == "CN=MiDeck" && Safe.Cert.Thumbprint == c.Thumbprint; });
            Test("la voz del equipo no entra sin el PIN", () => { using (var a = new Seat(Port, "/api/voz", hi.Replace("123456", "000000") + "}", false, true)) return Until(4, () => a["code"] == "401"); });
            Test("puesto: la imagen de OBS sigue a la escena, sin repetir el trabajo por cada teléfono", () =>
            {
                using (var one = new Seat(Port, "/api/ndi/vivo", hi + ",\"programa\":\"si\"}", true)) using (var two = new Seat(Port, "/api/ndi/vivo", hi + ",\"programa\":\"si\"}", true))
                {
                    bool a = Until(4, () => one.Frame == "Juego" && two.Frame == "Juego"); obs.Scene = "Cámara"; bool b = Until(2, () => one.Frame == "Cámara" && two.Frame == "Cámara");
                    int n = obs.Pictures; Thread.Sleep(2000); n = obs.Pictures - n; return a && b && n >= 8 && n <= 18;
                }
            });
            Test("puesto: una imagen que no cambia no se manda una y otra vez", () => { using (var one = new Seat(Port, "/api/ndi/vivo", hi + ",\"programa\":\"si\"}", true)) { if (!Until(4, () => one.Frame == obs.Scene)) return false; int n = one.Texts; Thread.Sleep(2500); n = one.Texts - n; return n >= 1 && n <= 4; } });
            Test("puesto: con muchos teléfonos mirando van menos imágenes por segundo", () =>
            {
                var all = new List<Seat>(); try
                {
                    for (int i = 0; i < 12; i++) all.Add(new Seat(Port, "/api/ndi/vivo", hi + ",\"programa\":\"si\"}", true));
                    if (!Until(5, () => all.TrueForAll(x => x.Frame == obs.Scene))) return false;
                    int n = obs.Pictures; Thread.Sleep(2000); n = obs.Pictures - n; return n >= 5 && n <= 10;
                }
                finally { all.ForEach(x => x.Dispose()); }
            });
            Test("varios teléfonos: noventa conexiones a la vez, todas atendidas enseguida", () =>
            {
                var all = new List<TcpClient>(); var buf = new byte[4096]; var ask = Encoding.ASCII.GetBytes("GET /api/estado HTTP/1.1\r\nHost: x\r\nX-Pin: 123456\r\nX-Telefono: " + Phone + "\r\n\r\n"); var t = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    for (int i = 0; i < 90; i++) { var c = new TcpClient("127.0.0.1", Port) { ReceiveTimeout = 4000 }; all.Add(c); c.GetStream().Write(ask, 0, ask.Length); }
                    foreach (var c in all) { int k = c.GetStream().Read(buf, 0, buf.Length); if (!Encoding.ASCII.GetString(buf, 0, k).StartsWith("HTTP/1.1 200")) return false; }
                    return t.ElapsedMilliseconds < 4000;
                }
                finally { all.ForEach(c => c.Close()); }
            });
            Test("varios teléfonos: la respuesta compartida no esconde lo que acaba de cambiar", () => { int b = IdOf("General", "Cuenta 1"); Func<string> v = () => Json.Str(Json.Obj(Json.Obj(Get("/api/estado").Data, "datos"), b.ToString()), "v"); for (int i = 0; i < 5; i++) { string was = v(); Post("/api/pulsar/" + b, ""); if (v() == was) return false; } return true; });
            Test("puesto: sin nadie mirando, deja de pedir imágenes a OBS", () => { Thread.Sleep(3600); int n = obs.Pictures; Thread.Sleep(600); return obs.Pictures == n; });
            seat.Dispose();
            Test("intercom: un puesto que se corta se ve como desconectado", () => Until(3, () => Json.Str(seatRow(), "aqui") == "False"));
        }
        Test("el presentador y los mensajes piden antes su botón", () => Get("/api/presentador").Code == 400 && Get("/api/mensaje").Code == 400);
        add("Pantalla", "presentador", ""); add("Escribir", "mensaje", ""); add("Acelera", "mensaje", "Acelera"); add("Cuenta", "tiempo", "2:00");
        Func<Dictionary<string, object>> stage = () => Get("/api/presentador").Data;
        Test("mensaje: sin pantalla abierta lo dice y el botón se enciende", () => Press("General", "Acelera").Body.Contains("ninguna pantalla") && Lit("General", "Acelera") && Lit("General", "Escribir"));
        Test("mensaje: llega a la pantalla, y al tocarlo se apaga el botón", () => { var d = stage(); return Json.Str(d, "mensaje") == "Acelera" && Post("/api/presentador/visto", "{\"n\":" + Json.Str(d, "n") + "}").Code == 200 && Json.Str(stage(), "mensaje") == "" && !Lit("General", "Acelera") && Json.Str(Get("/api/mensaje").Data, "visto") == "True"; });
        Test("mensaje: tocar uno antiguo no quita el nuevo", () => { string old = Json.Str(stage(), "n"); Post("/api/mensaje", "{\"texto\":\"Uno\"}"); Post("/api/presentador/visto", "{\"n\":" + old + "}"); return Json.Str(stage(), "mensaje") == "Uno"; });
        Test("mensaje: otro toque lo quita y no caben más de 80 letras", () => Press("General", "Acelera").Code == 200 && Press("General", "Acelera").Code == 200 && Json.Str(stage(), "mensaje") == "" && Post("/api/mensaje", "{\"texto\":\"" + new string('a', 81) + "\"}").Code == 400);
        Test("la pantalla muestra el temporizador en marcha", () => { Press("General", "Cuenta"); string s = Json.Write(stage()["tiempos"]); Press("General", "Cuenta"); return s.Contains("\"nombre\":\"Cuenta\"") && (s.Contains("120") || s.Contains("119")) && Json.Write(stage()["tiempos"]) == "[]"; });
        obs.Live = true;
        Test("la pantalla muestra el tiempo en directo", () => Until(5, () => { int s; return int.TryParse(Json.Str(stage(), "directo"), out s) && s >= 5 && s < 9; }));
        obs.Live = false;
        Test("y lo quita al terminar", () => Until(5, () => Json.Str(stage(), "directo") == "-1"));
        // Comentarios del chat, aspecto común, logo y capítulos.
        using (var tw = new FakeChat())
        {
            Func<Dictionary<string, object>> pub = () => Get("/grafico/estado").Data; Func<Dictionary<string, object>> read = () => Post("/api/chat", "{\"canal\":\"micanal\",\"desde\":0,\"marca\":0}").Data;
            Func<string, int> num = t => { foreach (var m in Program.Items(read(), "mensajes")) if (Json.Str(m, "texto") == t) return int.Parse(Json.Str(m, "n")); return 0; };
            Func<string, Answer> air = t => Post("/api/chat/pantalla", "{\"canal\":\"micanal\",\"n\":" + num(t) + "}");
            add("Chat", "chat", "micanal"); read(); Until(8, () => tw.Ready); tw.Say("ana", "a1", "Hola <b>a</b> todos"); tw.Say("luis", "l1", "Otro"); tw.Say("ana", "a2", "Tercero");
            Test("comentario: sale en pantalla el que se elige, con su autor", () => Until(5, () => num("Tercero") > 0) && Json.Str(pub(), "chat") == "0" && air("Hola <b>a</b> todos").Code == 200 && Json.Str(pub(), "quien") == "ana" && Json.Str(pub(), "dice") == "Hola <b>a</b> todos" && Json.Str(read(), "pantalla") == num("Hola <b>a</b> todos").ToString());
            Test("comentario: se quita al pedirlo, y uno que no existe se rechaza", () => Post("/api/chat/pantalla", "{}").Code == 200 && Json.Str(pub(), "chat") == "0" && Json.Str(pub(), "dice") == "" && Post("/api/chat/pantalla", "{\"canal\":\"micanal\",\"n\":999}").Code == 400 && Post("/api/chat/pantalla", "{\"canal\":\"otro\",\"n\":1}").Code == 400);
            Test("comentario: si lo borran en Twitch, se quita solo; si borran otro, no", () => { air("Otro"); tw.Line("@target-msg-id=a2 :tmi.twitch.tv CLEARMSG #micanal :Tercero"); bool kept = Until(3, () => num("Tercero") == 0) && Json.Str(pub(), "quien") == "luis"; tw.Line(":tmi.twitch.tv CLEARCHAT #micanal :luis"); return kept && Until(3, () => Json.Str(pub(), "chat") == "0"); });
            Test("comentario: dura lo que se elija", () => Change(c => c["graficos"] = Json.Parse("{\"comentario\":1}")) && air("Hola <b>a</b> todos").Code == 200 && Json.Str(pub(), "chat") != "0" && Until(3, () => Json.Str(pub(), "chat") == "0"));
        }
        Func<string, bool> style = j => Change(c => c["graficos"] = Json.Parse(j)); Func<Dictionary<string, object>> look = () => Get("/grafico/estado").Data;
        add("Logo", "logo", "");
        Test("logo: sin elegirlo, el botón lo dice", () => style("{}") && Press("General", "Logo").Code == 400 && Json.Str(look(), "logo") == "");
        Test("aspecto: el diseño, el color y el logo llegan a la página de OBS", () =>
        {
            string png; using (var b = new System.Drawing.Bitmap(8, 8)) using (var ms = new MemoryStream()) { b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()); }
            string name = Json.Str(Editor("POST", "imagen", png).Data, "nombre");
            return style("{\"diseno\":\"claro\",\"color\":\"#00aa55\",\"logo\":\"" + name + "\",\"logoen\":\"bi\",\"logotam\":20}") && Json.Str(look(), "diseno") == "claro" && Json.Str(look(), "general") == "#00aa55" && Json.Str(look(), "logo") == name && Json.Str(look(), "logoen") == "bi" && Json.Str(look(), "logotam") == "20" && Json.Str(Get("/grafico/logo").Data, "png") == png;
        });
        Test("logo: el botón lo quita y lo pone", () => { bool a = Lit("General", "Logo"); Press("General", "Logo"); bool off = Json.Str(look(), "logo") == "" && !Lit("General", "Logo"); Press("General", "Logo"); return a && off && Json.Str(look(), "logo") != ""; });
        Test("aspecto: un rótulo sin color propio usa el general", () => { Change(c => { var l = new List<object>(Program.Items(((dynamic)c["paginas"])[0], "botones").ToArray()); l.Add(Json.Parse("{\"texto\":\"Gen\",\"tipo\":\"rotulos\",\"valor\":[\"0\\n\\nizq\",\"Ana\"]}")); ((dynamic)c["paginas"])[0]["botones"] = l.ToArray(); }); Press("General", "Gen"); string k = Json.Str(look(), "color"); Press("General", "Gen"); return k == "#00aa55"; });
        Test("aspecto: se rechaza lo que no vale", () => !style("{\"diseno\":\"x\"}") && !style("{\"color\":\"rojo\"}") && !style("{\"logo\":\"../pin\"}") && !style("{\"logotam\":90}") && style("{}"));
        Test("capítulos: un momento de la grabación aparece en el editor", () => { obs.Recording = true; add("Mom", "momento", "0:Gol"); bool ok = Press("General", "Mom").Code == 200; obs.Recording = false; var l = Program.Items(Editor("GET", "capitulos", null).Data, "lista"); return ok && l.Count == 1 && Json.Str(l[0], "titulo").StartsWith("Grabación del ") && Json.Str(l[0], "texto") == "0:00 Gol"; });
        Func<Dictionary<string, object>> game = () => Json.Obj(look(), "marcador"); string board = "";
        add("Mar", "marcador", "baja\n10\n3\nac\n1C,2C\nTigres\n#1f6feb\nLobos\n#e0182d");
        Func<string, Answer> tell = j => Post("/api/marcador/" + board, j);
        Test("marcador: el botón abre su panel y no se ve hasta pedirlo", () => { board = Json.Str(Press("General", "Mar").Data, "marcador"); var d = Get("/api/marcador/" + board).Data; return Json.Str(d, "a") == "Tigres" && Json.Str(d, "ms") == "600000" && Json.Str(d, "corre") == "False" && game() == null && !Lit("General", "Mar"); });
        Test("marcador: los tantos llegan a OBS y no bajan de cero", () => { tell("{\"que\":\"punto\",\"lado\":\"a\",\"n\":3}"); tell("{\"que\":\"punto\",\"lado\":\"b\",\"n\":-1}"); return tell("{\"que\":\"ver\",\"si\":true}").Code == 200 && Json.Str(game(), "pa") == "3" && Json.Str(game(), "pb") == "0" && Json.Str(game(), "sitio") == "ac" && Lit("General", "Mar"); });
        Test("marcador: el reloj baja, dos teléfonos no lo cambian dos veces y se ajusta", () => { tell("{\"que\":\"reloj\",\"si\":true}"); tell("{\"que\":\"reloj\",\"si\":true}"); Thread.Sleep(400); long a = long.Parse(Json.Str(game(), "ms")); tell("{\"que\":\"mueve\",\"n\":-60}"); long b = long.Parse(Json.Str(game(), "ms")); tell("{\"que\":\"reloj\",\"si\":false}"); return a < 599800 && a > 590000 && b < 539800 && b > 530000 && Json.Str(game(), "corre") == "False"; });
        Test("marcador: al llegar a cero se para y no se puede poner en marcha", () => { tell("{\"que\":\"mueve\",\"n\":-600}"); return Json.Str(game(), "ms") == "0" && tell("{\"que\":\"reloj\",\"si\":true}").Code == 400; });
        Test("marcador: otra parte repone el tiempo, y se cambian los nombres", () => tell("{\"que\":\"parte\",\"n\":1}").Code == 200 && Json.Str(game(), "ms") == "600000" && Json.Str(game(), "parte") == "2C" && tell("{\"que\":\"nombres\",\"a\":\"Osos\",\"b\":\"Lobos\"}").Code == 200 && Json.Str(game(), "a") == "Osos" && Json.Str(game(), "pa") == "3");
        Test("marcador: rechaza lo que no vale", () => tell("{\"que\":\"parte\",\"n\":9}").Code == 400 && tell("{\"que\":\"punto\",\"lado\":\"c\",\"n\":1}").Code == 400 && tell("{\"que\":\"nombres\",\"a\":\"\",\"b\":\"x\"}").Code == 400 && tell("{\"que\":\"otra\"}").Code == 400 && Post("/api/marcador/NOESTA", "{\"que\":\"cero\"}").Code == 400 && !Change(c => ((dynamic)c["paginas"])[0]["botones"][0] = Json.Parse("{\"texto\":\"M\",\"tipo\":\"marcador\",\"valor\":\"baja\n0\n1\nai\n\nA\n#000000\nB\n#000000\"}")));
        Test("informe: al terminar el directo aparece, con escenas, tiempo y marcador", () =>
        {
            string was = obs.Scene; int before = Program.Items(Editor("GET", "informes", null).Data, "lista").Count;
            obs.Live = true; Thread.Sleep(2500);
            obs.Scene = was == "Final" ? "Juego" : "Final"; Thread.Sleep(2500); tell("{\"que\":\"punto\",\"lado\":\"b\",\"n\":2}"); Press("General", "Mom"); obs.Live = false;
            if (!Until(6, () => Program.Items(Editor("GET", "informes", null).Data, "lista").Count == before + 1)) return false;
            var r = Program.Items(Editor("GET", "informes", null).Data, "lista")[0]; obs.Scene = was;
            return Json.Str(r, "titulo").StartsWith("Directo del ") && Json.Str(r, "directo") == "0:00:05" && Json.Str(r, "cambios") == "1" && Program.Items(r, "escenas").Count == 2 && Json.Str(r, "marcador") == "Osos 3 - 2 Lobos" && Json.Str(r, "perdidos") == "0" && Json.Write(r["momentos"]).Contains("Gol") && Get("/api/estado").Body.Contains("Directo terminado");
        });
        Test("informe: solo se lee desde el editor", () => Get("/api/editor/informes").Code == 403);
        Test("marcador: partido nuevo, y se quita de OBS", () => tell("{\"que\":\"cero\"}").Code == 200 && Json.Str(game(), "pa") == "0" && Json.Str(game(), "parte") == "1C" && tell("{\"que\":\"ver\",\"si\":false}").Code == 200 && game() == null);
        Test("capítulos: cumplen lo que pide YouTube", () =>
        {
            Func<double, string, bool, Chapters.Mark> m = (at, name, block) => new Chapters.Mark { At = at, Name = name, Block = block }; int n;
            string t = Chapters.Text(new List<Chapters.Mark> { m(3725, "Fin", true), m(40, "Saludo", true), m(44, "Risa", false), m(100, "Error", true), m(105, "Entrevista <1>", true) }, out n);
            return n == 4 && t == "0:00 Inicio\n0:40 Saludo\n1:40 Entrevista 1\n1:02:05 Fin";
        });

        obs.Stop();
        Test("al cerrar OBS, «Mi OBS» se queda", () => Until(8, () => Json.Str(Get("/api/estado").Data, "obs") == "False") && PageNames().Contains("Mi OBS"));
    }

    static void WithAtem()
    {
        Console.WriteLine("ATEM");
        foreach (string w in new[] { "macro:x", "macro:", "barra:-1", "duracion:0", "duracion:5", "aux:0:1", "aux:1", "rotulo:5", "programa:1\\n", "sonido:0", "nivel:1", "pip:bder:x:1", "pip:bder:m" })
            Test("se rechaza una orden mal escrita: " + w, () => { var c = Config(); ((dynamic)c["paginas"])[0]["botones"][0] = Json.Parse("{\"texto\":\"x\",\"tipo\":\"atem\",\"valor\":\"" + w + "\"}"); return Save(c).Code == 400; });
        FakeAtem atem;
        try { atem = new FakeAtem(); } catch (SocketException) { Console.WriteLine("  (sin probar: otro programa usa el puerto 9910)"); return; }
        Test("se guarda su dirección, una acción por cámara y su panel", () => Change(c => { c["atem"] = Json.Parse("{\"direccion\":\"127.0.0.1\"}"); c["automaticas"] = new object[] { Json.Parse("{\"id\":\"c1\",\"activa\":true,\"cuando\":\"camaraatem\",\"entrada\":\"3\",\"tipo\":\"avisos\"}") }; var l = new List<object>(Program.Items(((dynamic)c["paginas"])[0], "botones").ToArray()); l.Add(Json.Parse("{\"texto\":\"Mezclador\",\"tipo\":\"panelatem\",\"valor\":\"\"}")); ((dynamic)c["paginas"])[0]["botones"] = l.ToArray(); }));
        Func<Dictionary<string, object>> now = () => Get("/api/atem").Data;
        Func<string, Answer> tell = v => Post("/api/atem", "{\"que\":\"" + v + "\"}");
        Func<string, string, string, bool> sent = (v, name, data) => { atem.Last = ""; return tell(v).Code == 200 && Until(2, () => atem.Last == name + " " + data); };
        Test("se conecta y lee macros, salida auxiliar y duración", () => Until(12, () => Json.Str(now(), "conectado") == "True") && Json.Write(now()["macros"]) == "[{\"id\":2,\"nombre\":\"Entrada\"}]" && Json.Str(now(), "duracion") == "1000" && Json.Write(now()["aux"]) == "[{\"id\":1,\"fuente\":1}]");
        Test("«Mi ATEM» no sale si ya hay un botón del panel", () => !PageNames().Contains("Mi ATEM"));
        var before = Config();
        Test("sin botones propios del ATEM, «Mi ATEM» sale sola con sus cámaras", () => Change(c => { foreach (var p in Program.Items(c, "paginas")) p["botones"] = Program.Items(p, "botones").FindAll(b => Json.Str(b, "tipo") != "panelatem"); })
            && Until(4, () => PageNames().EndsWith("Mi ATEM") && string.Join(",", Program.Items(PagesNow().Find(p => Json.Str(p, "nombre") == "Mi ATEM"), "botones").ConvertAll(b => Json.Str(b, "texto")).ToArray()) == "Cam 1,Cam 2,Cam 3,CUT,AUTO,Rótulo,Panel ATEM,Luz de cámara,Automática"));
        Test("«Mi ATEM»: sus botones mandan la orden, se encienden y abren el panel", () => Press("Mi ATEM", "Cam 2").Code == 200 && atem.Last == "CPgI 00-00-00-02" && Until(2, () => Lit("Mi ATEM", "Cam 2") && !Lit("Mi ATEM", "Cam 1")) && Press("Mi ATEM", "Panel ATEM").Body.Contains("panelatem") && Get("/api/luz").Code == 200 && Press("Mi ATEM", "Cam 1").Code == 200);
        Test("«Mi ATEM» se puede quitar y volver a poner", () => Change(c => Json.Obj(c, "atem")["pagina"] = false) && !PageNames().Contains("Mi ATEM") && Change(c => Json.Obj(c, "atem")["pagina"] = true) && PageNames().Contains("Mi ATEM") && Save(before).Code == 200 && !PageNames().Contains("Mi ATEM"));
        string file = Path.Combine(Dir, "control.log"); File.Delete(file);
        Test("poner la cámara de la acción la ejecuta", () => tell("programa:2").Code == 200 && !File.Exists(file) && tell("programa:3").Code == 200 && Until(3, () => File.Exists(file) && File.ReadAllText(file).Contains("avisos True")));
        Test("macro: la ejecuta y otro toque la para", () => sent("macro:2", "MAct", "00-02-00-00") && Until(2, () => Json.Str(now(), "macro") == "2") && sent("macro:2", "MAct", "FF-FF-01-00") && Until(2, () => Json.Str(now(), "macro") == "-1"));
        Test("macro: una que no existe se dice", () => tell("macro:9").Code == 400);
        Test("duración: cambia los tres tipos", () => { atem.Log.Clear(); return tell("duracion:500").Code == 200 && Until(2, () => Json.Str(now(), "duracion") == "500") && atem.Log.Count == 3; });
        Test("palanca: manda la posición", () => sent("barra:2500", "CTPs", "00-00-09-C4") && Until(2, () => Json.Str(now(), "barra") == "2500"));
        Test("salida auxiliar: cambia la fuente", () => sent("aux:1:2", "CAuS", "01-00-00-02") && tell("aux:2:1").Code == 400 && tell("aux:1:77").Code == 400);
        Test("rótulo suave: pide el estado que falta y no lo repite", () => { bool ok = sent("rotulo:1:si", "DDsA", "01-00-01-00") && Until(2, () => ((System.Collections.IList)now()["dsk"])[0].Equals(true)); atem.Last = ""; return ok && tell("rotulo:1:si").Code == 200 && atem.Last == ""; });
        Test("la luz del teléfono está encendida", () => Json.Str(Get("/api/estado").Data, "atem") == "True");
        Test("luz de cámara: su botón se guarda y la abre", () => Change(c => { var l = new List<object>(Program.Items(((dynamic)c["paginas"])[0], "botones").ToArray()); l.Add(Json.Parse("{\"texto\":\"Luz\",\"tipo\":\"luz\",\"valor\":\"\"}")); ((dynamic)c["paginas"])[0]["botones"] = l; }) && Press("General", "Luz").Body.Contains("\"luz\":true"));
        Func<int, string> lamp = n => { foreach (Dictionary<string, object> f in (System.Collections.IList)Get("/api/luz").Data["fuentes"]) if (Json.Str(f, "id") == n.ToString()) return Json.Str(f, "luz"); return "falta"; };
        Test("luz: roja al aire, verde en previo y apagada si no", () => tell("barra:10000").Code == 200 && tell("programa:1").Code == 200 && Until(2, () => lamp(1) == "aire" && lamp(2) == "previo" && lamp(3) == ""));
        Test("luz: en plena transición las dos cámaras están al aire", () => tell("barra:3000").Code == 200 && Until(2, () => lamp(1) == "aire" && lamp(2) == "aire") && tell("barra:10000").Code == 200 && Until(2, () => lamp(2) == "previo"));
        Test("luz: roja también si la cámara sale por un rótulo", () => { atem.Light(3, 1); return Until(2, () => lamp(3) == "aire" && lamp(1) == "aire"); });
        // Sonido e imagen dentro de imagen, con el mezclador clásico.
        Func<string, string, string> heard = (id, k) => { foreach (Dictionary<string, object> x in (System.Collections.IList)now()["sonido"]) if (Json.Str(x, "id") == id) return Json.Str(x, k); return "falta"; };
        Func<string, string> pip = k => Json.Str(Json.Obj(now(), "pip"), k);
        Test("sonido: lee las entradas con su nombre, su estado y su volumen", () => heard("1", "nombre") == "Cam 1" && heard("1301", "nombre") == "Micrófono 1" && heard("1301", "modo") == "1" && heard("1301", "nivel") == "80" && Json.Str(now(), "general") == "80");
        Test("sonido: cierra, y otro toque lo deja como estaba", () => sent("sonido:1", "CAMI", "01-00-00-01-00-00-00-00-00-00-00-00") && Until(2, () => heard("1", "modo") == "0") && sent("sonido:1", "CAMI", "01-00-00-01-02-00-00-00-00-00-00-00") && Until(2, () => heard("1", "modo") == "2"));
        Test("sonido: cambia el volumen de una entrada y el general, hasta cero", () => tell("nivel:1301:40").Code == 200 && Until(2, () => heard("1301", "nivel") == "40" && heard("1301", "modo") == "1") && tell("nivel:0:0").Code == 200 && atem.Last.StartsWith("CAMM 01-00-00-00") && Until(2, () => Json.Str(now(), "general") == "0"));
        Test("sonido: una entrada que no existe se dice", () => tell("sonido:77").Code == 400 && tell("nivel:77:5").Code == 400);
        Test("imagen pequeña: prepara el Key, la coloca y la muestra", () => { atem.Log.Clear(); return tell("pip:bder:m:2").Code == 200 && string.Join("|", atem.Log.ConvertAll(x => x.Substring(0, 4)).ToArray()) == "CKeF|CKTp|CKDV|CKOn" && atem.Log[2].StartsWith("CKDV 00-00-00-1F-00-00-00-00-00-00-01-5E-00-00-01-5E-00-00-26-48-FF-FF-EB-7E-00-00-00-00") && Until(2, () => pip("on") == "True" && pip("sitio") == "bder" && pip("tam") == "m" && pip("fuente") == "2"); });
        Test("imagen pequeña: se mueve sin quitarla, y el mismo toque la quita", () => { atem.Log.Clear(); return tell("pip:aizq:p:2").Code == 200 && atem.Log.Count == 2 && Until(2, () => pip("sitio") == "aizq") && tell("pip:aizq:p:2:si").Code == 200 && atem.Log.Count == 2 && tell("pip:aizq:p:2").Code == 200 && Until(2, () => pip("on") == "False"); });
        // Realización automática y escaleta.
        Action<string> add = b => Change(c => { var l = new List<object>(Program.Items(((dynamic)c["paginas"])[0], "botones").ToArray()); l.Add(Json.Parse(b)); ((dynamic)c["paginas"])[0]["botones"] = l; });
        tell("barra:10000"); tell("programa:1");
        add("{\"texto\":\"Auto\",\"tipo\":\"realizacion\",\"valor\":\"1:corte:atem:orden\\n1\\n2\\n3\"}");
        Test("realización automática: cambia en orden y se enciende", () => Press("General", "Auto").Code == 200 && Lit("General", "Auto") && Until(3, () => Json.Str(now(), "programa") == "2") && Until(3, () => Json.Str(now(), "programa") == "3") && Until(3, () => Json.Str(now(), "programa") == "1"));
        Test("realización automática: se para al poner otra cámara a mano, y lo dice", () => tell("programa:3").Code == 200 && Until(2, () => !Lit("General", "Auto")) && Json.Str(Json.Obj(Get("/api/estado").Data, "macro"), "texto").Contains("otra cámara") && !Until(1.6, () => Json.Str(now(), "programa") != "3"));
        Test("realización automática: otro toque la para", () => Press("General", "Auto").Code == 200 && Press("General", "Auto").Body.Contains("parada") && !Lit("General", "Auto") && !Until(1.6, () => Json.Str(now(), "programa") != "3"));
        add("{\"texto\":\"Programa\",\"tipo\":\"escaleta\",\"valor\":[\"60\\nSaludo\\natem:programa:1\\natem:rotulo:1:no\",\"0\\nEntrevista\\nobs:escena:Juego\\natem:programa:2\",\"30\\nCierre\"]}"); add("{\"texto\":\"Pres\",\"tipo\":\"presentador\",\"valor\":\"\"}");
        string plan = ""; Func<string, int, int, Answer> run = (what, from, to) => Post("/api/escaleta/" + plan, "{\"que\":\"" + what + "\",\"desde\":" + from + ",\"a\":" + to + "}");
        Func<Dictionary<string, object>> team = () => Json.Obj(Get("/api/presentador").Data, "escaleta");
        Test("escaleta: se abre parada, con sus bloques", () => { plan = Json.Str(Press("General", "Programa").Data, "escaleta"); var d = Get("/api/escaleta/" + plan).Data; return Json.Str(d, "en") == "-1" && Json.Str(d, "total") == "90" && Program.Items(d, "bloques").Count == 3 && team() == null && !Lit("General", "Programa"); });
        Test("escaleta: al empezar pone su cámara y el equipo ve qué toca", () => run("empezar", -1, 0).Code == 200 && Until(3, () => Json.Str(now(), "programa") == "1") && Json.Str(team(), "ahora") == "Saludo" && Json.Str(team(), "sigue") == "Entrevista" && int.Parse(Json.Str(team(), "queda")) > 50 && Lit("General", "Programa"));
        Test("escaleta: dos teléfonos a la vez avanzan un solo bloque; si OBS falla, la cámara cambia igual", () => run("siguiente", 0, 0).Code == 200 && run("siguiente", 0, 0).Code == 200 && Json.Str(team(), "ahora") == "Entrevista" && team()["queda"] == null && Until(9, () => Json.Str(now(), "programa") == "2") && Until(3, () => Json.Str(Get("/api/escaleta/" + plan).Data, "fallo") != ""));
        Test("escaleta: salta, calcula el adelanto y termina", () => run("ir", 1, 2).Code == 200 && Json.Str(team(), "sigue") == "" && int.Parse(Json.Str(Get("/api/escaleta/" + plan).Data, "desfase")) < -30 && run("ir", 2, 9).Code == 400 && run("siguiente", 2, 0).Code == 200 && team() == null && run("siguiente", 0, 0).Code == 400);
        Test("escaleta: el puesto de cámara también lo ve", () => { add("{\"texto\":\"Pu\",\"tipo\":\"puesto\",\"valor\":\"\"}"); run("empezar", -1, 0); using (var a = new Seat(Port, "/api/puesto", "{\"pin\":\"123456\",\"telefono\":\"" + Phone + "\",\"camara\":\"1\"}", false)) return Until(3, () => Json.Str(Json.Obj(a.Now, "escaleta"), "ahora") == "Saludo") && run("terminar", 0, 0).Code == 200 && Until(3, () => Json.Obj(a.Now, "escaleta") == null); });
        // Ensayo de la escaleta, rótulos y cuenta atrás.
        Test("ensayo: corren los tiempos sin tocar la cámara, y dice qué haría", () => { tell("programa:3"); Until(3, () => Json.Str(now(), "programa") == "3"); var d = run("ensayar", -1, 0).Data; Thread.Sleep(500); return Json.Str(d, "ensayo") == "True" && Json.Str(d, "en") == "0" && Json.Str(d, "haria").Contains("ATEM: ") && Json.Str(d, "haria").Contains("quitar el DSK 1") && Json.Str(now(), "programa") == "3" && Json.Str(team(), "ensayo") == "True"; });
        Test("ensayo: al pasar de bloque tampoco cambia nada", () => { var d = run("siguiente", 0, 0).Data; Thread.Sleep(500); return Json.Str(d, "en") == "1" && Json.Str(d, "haria").Contains("escena Juego") && Json.Str(d, "fallo") == "" && Json.Str(now(), "programa") == "3"; });
        Test("ensayo: desde él se empieza de verdad, y en marcha no se puede ensayar", () => run("empezar", 1, 0).Code == 200 && Json.Str(team(), "ensayo") == "False" && Until(3, () => Json.Str(now(), "programa") == "1") && run("ensayar", 0, 0).Code == 400 && Json.Str(team(), "ahora") == "Saludo" && run("terminar", 0, 0).Code == 200 && team() == null);
        Func<Dictionary<string, object>> pic = () => Get("/grafico/estado").Data;
        add("{\"texto\":\"Uno\",\"tipo\":\"rotulos\",\"valor\":[\"0\\n#112233\\nder\",\"Ana Pérez\\nDirectora\"]}"); add("{\"texto\":\"Gente\",\"tipo\":\"rotulos\",\"valor\":[\"1\\n#e0182d\\nizq\",\"Luis\\nInvitado\",\"Eva\"]}");
        Test("rótulos: la página de OBS se abre sin PIN en este PC y no enseña nada al principio", () => { var a = Get("/grafico"); return a.Code == 200 && a.Body.Contains("background:transparent") && Json.Str(pic(), "on") == "False" && Json.Str(pic(), "cuenta") == "-1" && Get("/grafico/otra").Code == 404 && Get("/grafico/otra/estado").Code == 404; });
        Test("rótulos: con una persona, el botón lo pone y lo quita", () => { Press("General", "Uno"); var d = pic(); bool on = Lit("General", "Uno"); Press("General", "Uno"); return Json.Str(d, "nombre") == "Ana Pérez" && Json.Str(d, "cargo") == "Directora" && Json.Str(d, "color") == "#112233" && Json.Str(d, "lado") == "der" && Json.Str(d, "on") == "True" && on && Json.Str(pic(), "on") == "False" && !Lit("General", "Uno"); });
        string people = "";
        Test("rótulos: con más, abre la lista; se elige y se quita solo", () => { people = Json.Str(Press("General", "Gente").Data, "rotulos"); var d = Get("/api/rotulos/" + people).Data; var on = Post("/api/rotulos/" + people, "{\"n\":1}").Data; return Program.Items(d, "personas").Count == 2 && Json.Str(d, "en") == "-1" && Json.Str(on, "en") == "1" && Json.Str(on, "ahora") == "Eva" && Json.Str(pic(), "cargo") == "" && Until(3, () => Json.Str(pic(), "on") == "False"); });
        Test("rótulos: otro nombre escrito en el momento, y se rechaza lo que no vale", () => Post("/api/rotulos/" + people, "{\"nombre\":\"Sol\",\"cargo\":\"Voz\"}").Code == 200 && Json.Str(pic(), "nombre") == "Sol" && Post("/api/rotulos/" + people, "{\"quitar\":true}").Code == 200 && Json.Str(pic(), "on") == "False" && Post("/api/rotulos/" + people, "{\"n\":7}").Code == 400 && Post("/api/rotulos/" + people, "{\"nombre\":\"" + new string('x', 61) + "\"}").Code == 400 && Post("/api/rotulos/NOESTA", "{\"n\":0}").Code == 400);
        add("{\"texto\":\"Prog2\",\"tipo\":\"escaleta\",\"valor\":[\"60\\nA\\nrotulo:Rita|Chef\",\"60\\nB\\nrotulo:\"]}"); add("{\"texto\":\"Inicio\",\"tipo\":\"inicio\",\"valor\":\"5\\nYa casi\\natem:programa:2\"}"); add("{\"texto\":\"Mac\",\"tipo\":\"macro\",\"valor\":[\"rotulo:Leo|DJ\"]}");
        Test("rótulos: salen al empezar un bloque, no en el ensayo, y otro bloque los quita", () =>
        {
            string keep = plan; plan = Json.Str(Press("General", "Prog2").Data, "escaleta");
            run("ensayar", -1, 0); Thread.Sleep(300); bool dry = Json.Str(pic(), "on") == "False"; run("terminar", 0, 0);
            run("empezar", -1, 0); bool on = Until(3, () => Json.Str(pic(), "on") == "True" && Json.Str(pic(), "nombre") == "Rita" && Json.Str(pic(), "cargo") == "Chef");
            run("siguiente", 0, 0); bool off = Until(3, () => Json.Str(pic(), "on") == "False"); run("terminar", 1, 0); plan = keep; return dry && on && off;
        });
        Test("rótulos: también en una macro", () => { Press("General", "Mac"); bool on = Json.Str(pic(), "nombre") == "Leo" && Json.Str(pic(), "on") == "True"; Post("/api/rotulos/" + people, "{\"quitar\":true}"); return on; });
        Test("cuenta atrás: se ve en OBS y en el botón, y al llegar a cero cambia de cámara", () => { tell("programa:1"); Press("General", "Inicio"); var d = pic(); return Json.Str(d, "texto") == "Ya casi" && int.Parse(Json.Str(d, "cuenta")) > 3500 && Lit("General", "Inicio") && Json.Str(now(), "programa") == "1" && Until(7, () => Json.Str(now(), "programa") == "2") && Until(4, () => Json.Str(pic(), "cuenta") == "-1"); });
        Test("cuenta atrás: mantener añade un minuto y otro toque la quita sin cambiar nada", () => { Press("General", "Inicio"); bool more = Post("/api/pulsar/" + IdOf("General", "Inicio") + "/largo", "").Code == 200 && int.Parse(Json.Str(pic(), "cuenta")) > 60000; Press("General", "Inicio"); return more && Json.Str(pic(), "cuenta") == "-1" && Post("/api/pulsar/" + IdOf("General", "Inicio") + "/largo", "").Code == 400; });
        CamTools(atem, now);
        Func<string, bool> moveTo = a => Change(c => c["atem"] = Json.Parse("{\"direccion\":\"" + a + "\"}"));
        atem.Stop();
        Test("si se corta, el teléfono avisa y la luz no se queda en rojo", () => Until(9, () => Get("/api/estado").Body.Contains("Se perdió la conexión con el ATEM")) && Json.Str(Get("/api/luz").Data, "conectado") == "False" && lamp(1) == "falta");
        Test("apagado: la luz se apaga y el teléfono dice qué mirar", () => Until(9, () => Json.Str(now(), "conectado") == "False" && Json.Str(now(), "estado").Contains("Mira que esté encendido")) && Json.Str(Get("/api/estado").Data, "atem") == "False");
        Test("en otra red: lo dice", () => moveTo("10.254.253.9") && Until(20, () => Json.Str(now(), "estado").Contains("otra red")));
        atem = new FakeAtem { Fair = true };
        Test("con otra dirección: al pulsar Buscar se encuentra y conecta", () => tell("buscar").Code == 200 && Until(12, () => Json.Str(now(), "conectado") == "True") && Json.Str(Json.Obj(Config(), "atem"), "direccion") == "10.254.253.9");
        atem.Stop();
        Test("sin dirección no hay luz", () => moveTo("") && Until(8, () => Get("/api/estado").Data["atem"] == null));
    }

    // ---- Herramientas del teléfono
    static void AddButton(string text, string type, string value) { Change(c => { var g = ((dynamic)c["paginas"])[0]; var l = new List<object>(Program.Items((Dictionary<string, object>)g, "botones").ToArray()); l.Add(new Dictionary<string, object> { { "texto", text }, { "tipo", type }, { "valor", value } }); g["botones"] = l.ToArray(); }); }
    static string Util(string text) { return Json.Str(Press("General", text).Data, "util"); }
    static Answer Tell(string key, params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return Post("/api/util/" + key, Json.Write(d)); }
    static bool Shows(string key, string text) { return Get("/api/util/" + key).Body.Contains(text); }
    static Dictionary<string, object> Over(string k) { return Json.Obj(Json.Obj(Get("/grafico/estado").Data, "mas"), k); }

    static void CamTools(FakeAtem atem, Func<Dictionary<string, object>> now)
    {
        Console.WriteLine("Herramientas del ATEM");
        AddButton("Aju", "ajustecamara", ""); AddButton("Cro", "croma", "1"); AddButton("Fot", "fotosatem", "");
        string aj = Util("Aju"), cr = Util("Cro"), fo = Util("Fot"); Func<string> last = () => { lock (atem.Log) return atem.Log.Count == 0 ? "" : atem.Log[atem.Log.Count - 1]; };
        Test("ajustes de cámara: se leen los valores de la cámara", () => { var b = Get("/api/util/" + aj).Body; return b.Contains("Ganancia") && b.Contains("\"n\":6,") && b.Contains("Iris") && b.Contains("0.5") && b.Contains("5600") && b.Contains("1/50") && !b.Contains("Contraste"); });
        Test("ajustes de cámara: el iris va con decimales y la ganancia en dB", () => { Tell(aj, "que", "pon", "cual", 0, "cam", 1, "valor", 0.25); bool a = last() == "CCmd 01-00-03-00-80-00-00-00-00-01-00-00-00-00-00-00-02-00-00-00-00-00-00-00"; Tell(aj, "que", "pon", "cual", 2, "cam", 1, "valor", 99); return a && last().StartsWith("CCmd 01-01-0D-00-01-00-00-01-00-00-00-00-00-00-00-00-24-"); });
        Test("ajustes de cámara: el tinte no cambia la temperatura", () => { Tell(aj, "que", "pon", "cual", 4, "cam", 1, "valor", -3); return last().StartsWith("CCmd 01-01-02-00-02-00-00-00-00-02-00-00-00-00-00-00-15-E0-FF-FD-"); });
        Test("ajustes de cámara: obturador, enfoque automático y cámara sin datos", () => { Tell(aj, "que", "obturador", "n", 100, "cam", 1); bool a = last().Contains("CCmd 01-01-05-00-03-00-00-00-00-00-00-01-00-00-00-00-00-00-27-10"); bool b = Tell(aj, "que", "foco", "cam", 1).Code == 200 && last().StartsWith("CCmd 01-00-01-00-00-"); Tell(aj, "que", "camara", "n", 2); bool c = Shows(aj, "no da datos"); Tell(aj, "que", "camara", "n", 1); return a && b && c && Tell(aj, "que", "pon", "cual", 5, "cam", 1, "valor", 1).Code == 400 && Tell(aj, "que", "pon", "cual", 0, "cam", 1, "valor", "x").Code == 400; });
        Test("croma: avisa si el Key no está preparado, lo prepara, lo pone y lo quita", () => { Tell(cr, "que", "tipo"); bool a = Until(2, () => Shows(cr, "Poner el croma")); Tell(cr, "que", "ver"); bool b = Until(2, () => Lit("General", "Cro")); Tell(cr, "que", "ver"); return a && b && Until(2, () => !Lit("General", "Cro")); });
        Test("croma: se elige la cámara y cada ajuste cambia solo el suyo", () => { Tell(cr, "que", "camara", "n", 3); bool a = last().StartsWith("CKeF 00-00-00-03"); Tell(cr, "que", "pon", "cual", 1, "valor", 35.5); bool b = last().StartsWith("CACK 00-02-00-00-00-00-01-63-00-00") && Until(2, () => Shows(cr, "35.5")); Tell(cr, "que", "pon", "cual", 0, "valor", 900); return a && b && last().StartsWith("CACK 00-01-00-00-03-E8") && Shows(cr, "35.5"); });
        Test("fotos: se ven por su nombre, se elige una y sale al aire", () => { bool a = Shows(fo, "Portada") && Shows(fo, "Foto 5"); Tell(fo, "que", "pon", "n", 0, "foto", 4); bool b = last().StartsWith("MPSS 03-00-01-04"); Tell(fo, "que", "aire", "n", 0); return a && b && Until(2, () => Json.Str(now(), "programa") == "3010") && Tell(fo, "que", "pon", "n", 0, "foto", 9).Code == 400; });
        AddButton("Pt", "ptz", "udp\n127.0.0.1\nAltar\nCoro"); AddButton("Pt2", "ptz", "tcp\n127.0.0.1\nA");
        using (var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 52381)))
        {
            udp.Client.ReceiveTimeout = 1500; Func<string> hear = () => { var from = new IPEndPoint(IPAddress.Any, 0); return BitConverter.ToString(udp.Receive(ref from), 8); }; string pt = Util("Pt");
            Test("cámara robotizada: va a una posición y la guarda", () => { Tell(pt, "que", "va", "n", 1); string a = hear(); Tell(pt, "que", "guardar"); bool b = Shows(pt, "quieres cambiar"); Tell(pt, "que", "va", "n", 0); return a == "81-01-04-3F-02-02-FF" && b && hear() == "81-01-04-3F-01-01-FF" && !Shows(pt, "quieres cambiar") && Tell(pt, "que", "va", "n", 7).Code == 400; });
            Test("cámara robotizada: se mueve, y se para sola si el teléfono calla", () => { Tell(pt, "que", "mueve", "x", -1, "y", 0, "z", 0); string a = hear(), b = hear(); string c = hear(); return a == "81-01-06-01-0C-0A-01-03-FF" && b == "81-01-06-01-01-01-03-03-FF" && c == "81-01-04-07-00-FF"; });
        }
        Test("cámara robotizada: por TCP, y lo dice si no responde", () =>
        {
            string pt = Util("Pt2"); var t = new TcpListener(IPAddress.Loopback, 5678); t.Start();
            try { Tell(pt, "que", "centro"); using (var c = t.AcceptTcpClient()) { var b = new byte[5]; int n = c.GetStream().Read(b, 0, 5); if (n != 5 || BitConverter.ToString(b) != "81-01-06-04-FF") return false; } } finally { t.Stop(); }
            Tell(pt, "que", "centro"); var e = Tell(pt, "que", "centro"); return e.Code == 400 && e.Body.Contains("no responde");
        });
        Test("una dirección de cámara de fuera de la red se rechaza", () => { var c = Config(); ((dynamic)c["paginas"])[0]["botones"][0] = Json.Parse("{\"texto\":\"x\",\"tipo\":\"ptz\",\"valor\":\"tcp\n8.8.8.8\nA\"}"); return Save(c).Code == 400; });
    }

    static Answer In(string lang, string method, string path, string body, bool editor)
    {
        var h = Me; if (lang != "") h["Cookie"] = "idioma=" + lang; if (editor) h["X-Editor"] = "1"; return Ask(method, path, body, h);
    }
    static void Languages()
    {
        Console.WriteLine("Idiomas");
        Test("idioma: en español si no se elige otro", () => { var p = Get("/").Body; return p.Contains("lang=\"es\"") && p.Contains(">Cerrar<"); });
        Test("idioma: el panel se sirve en inglés", () => { var p = In("en", "GET", "/", null, false).Body; return p.Contains("lang=\"en\"") && p.Contains(">Close<") && !p.Contains(">Cerrar<"); });
        Test("idioma: un idioma desconocido se queda en español", () => Get("/").Body == In("xx", "GET", "/", null, false).Body);
        AddButton("Cerrar", "listaequipo", "Guardar"); string key = Util("Cerrar");
        Test("idioma: los nombres de tus botones y páginas no se traducen", () => { var b = In("en", "GET", "/api/botones", null, false).Body; return b.Contains("\"texto\":\"Cerrar\"") && b.Contains("\"nombre\":\"Directo\"") && In("en", "GET", "/api/util/" + key, null, false).Body.Contains("\"titulo\":\"Cerrar\""); });
        Test("idioma: el editor recibe la configuración sin tocar", () => In("en", "GET", "/api/editor/config", null, true).Body.Contains("\"texto\":\"Cerrar\""));
        Test("idioma: los errores salen en inglés y en español", () => { string id = IdOf("General", "Mal").ToString(); var e = In("en", "POST", "/api/pulsar/" + id, "", false); var s = Post("/api/pulsar/" + id, ""); return e.Code == 400 && s.Code == 400 && e.Body != s.Body && !Accent.IsMatch(e.Body); });
    }
    static readonly System.Text.RegularExpressions.Regex Accent = new System.Text.RegularExpressions.Regex("[áéíóúñ¿¡]");
    static void Tools()
    {
        Console.WriteLine("Herramientas del teléfono");
        foreach (string b in new[] { "repite|1:50", "repite|10:5", "votacion|micanal\n¿?\nSolo una", "votacion|mi canal\nA\nB\nC", "sorteo|micanal\n", "cinta|9\nHola", "patrocinadores|10\nbd\n12\n../pin|X", "croma|5", "ptz|tcp\n\nA", "listaequipo|", "planos|sin barra", "bajamusica|Micro\nMicro\n2", "bajamusica|Micro\nIntro\n9", "perfil|../x", "perfil|con" })
            Test("se rechaza un valor que no vale: " + b.Replace("\n", " / "), () => { var p = b.Split(new[] { '|' }, 2); var c = Config(); ((dynamic)c["paginas"])[0]["botones"][0] = Json.Parse("{\"texto\":\"x\",\"tipo\":\"" + p[0] + "\",\"valor\":\"" + p[1] + "\"}"); return Save(c).Code == 400; });
        var obs = new FakeObs(ObsPort, "clave-de-prueba"); Until(8, () => Json.Str(Get("/api/estado").Data, "obs") == "True");
        AddButton("Rep", "repite", "5:50");
        Test("repetición: explica cómo activar el búfer si está parado", () => { var a = Press("General", "Rep"); return a.Code == 400 && a.Body.Contains("Búfer de repetición") && !Lit("General", "Rep"); });
        obs.Buffer = true; obs.Scene = "Cámara";
        Test("repetición: sale a cámara lenta, con los últimos segundos, y vuelve sola", () => { bool a = Press("General", "Rep").Code == 200 && Until(4, () => obs.Scene == "MiDeck repetición"); string at = obs.Cursor; bool lit = Lit("General", "Rep"); return a && lit && at == "15000" && Json.Str(obs.Clip, "speed_percent") == "50" && Json.Str(obs.Clip, "local_file") == "C:/rep1.mp4" && obs.Fit == "1280" && Until(5, () => obs.Scene == "Cámara") && !Lit("General", "Rep"); });
        Test("repetición: otro toque la corta", () => { Press("General", "Rep"); bool a = Until(4, () => obs.Scene == "MiDeck repetición"); Press("General", "Rep"); return a && obs.Scene == "Cámara" && Json.Str(obs.Clip, "local_file") == "C:/rep2.mp4"; });
        Test("repetición: si cambias de escena mientras tanto, no te la quita", () => { Press("General", "Rep"); bool a = Until(4, () => obs.Scene == "MiDeck repetición"); obs.Scene = "Juego"; return a && Until(5, () => !Lit("General", "Rep")) && obs.Scene == "Juego"; });
        using (var chat = new FakeChat(6677))
        {
            AddButton("Vot", "votacion", "micanal\n¿Qué jugamos?\nCarreras\nFútbol"); AddButton("Sor", "sorteo", "micanal\n!yo"); string vo = Util("Vot"), so = Util("Sor");
            Test("votación: no sale nada en OBS hasta empezarla", () => Over("voto") == null && Shows(vo, "Todavía no ha empezado"));
            Test("votación: cuenta un voto por persona, el último, con número o texto", () =>
            {
                Tell(vo, "que", "abre"); if (!Until(6, () => chat.Ready)) return false; Thread.Sleep(200); chat.Say("ana", "1", "1"); chat.Say("ana", "2", "2"); chat.Say("luis", "3", "fútbol"); chat.Say("eva", "4", "!1"); chat.Say("sol", "5", "hola 1"); chat.Say("leo", "6", "9");
                return Until(3, () => Json.Str(Over("voto"), "n") == "3") && Get("/grafico/estado").Body.Contains("[[\"Carreras\",33],[\"Fútbol\",67]]") && Lit("General", "Vot");
            });
            Test("votación: cerrada ya no cuenta, y se cambia la pregunta desde el teléfono", () => { Tell(vo, "que", "cierra"); chat.Say("pau", "7", "1"); Thread.Sleep(500); bool a = Json.Str(Over("voto"), "n") == "3" && Json.Str(Over("voto"), "abierta") == "False"; bool b = Tell(vo, "que", "cambia", "p", "¿Seguimos?", "o", "Sí, No, Quizá").Code == 200 && Json.Str(Over("voto"), "q") == "¿Seguimos?" && Shows(vo, "Quizá"); Tell(vo, "que", "ver"); return a && b && Over("voto") == null && Tell(vo, "que", "cambia", "p", "x", "o", "Una").Code == 400; });
            Test("sorteo: se apunta quien escribe la palabra, una vez, y no gana dos veces", () =>
            {
                Tell(so, "que", "abre"); Thread.Sleep(300); foreach (string w in new[] { "ana", "luis", "ana" }) chat.Say(w, "s" + w, "!YO"); chat.Say("eva", "s4", "yo"); if (!Until(3, () => Json.Str(Over("sorteo"), "n") == "2")) return false;
                Tell(so, "que", "saca"); string a = Json.Str(Over("sorteo"), "gana"); Tell(so, "que", "saca"); string b = Json.Str(Over("sorteo"), "gana"); return a != b && (a == "ana" || a == "luis") && (b == "ana" || b == "luis") && Tell(so, "que", "saca").Code == 400;
            });
        }
        AddButton("Pre", "preguntas", "Pregunta al coro"); string pr = Util("Pre"), door = ""; Func<string, string, Answer> crowd = (m, b) => Ask(m, door, b, new Dictionary<string, string>());
        Test("preguntas: cerradas, la página no deja enviar", () => { door = "/p/abc234"; return crowd("GET", null).Code == 404 && crowd("POST", "{\"texto\":\"hola hola\"}").Code == 404; });
        Test("preguntas: al abrir, el público entra sin PIN y solo a su página", () => { var m = Regex.Match(Tell(pr, "que", "abre").Body, "http://127.0.0.1:18797(/p/[a-z0-9]{6})\""); door = m.Groups[1].Value; var a = crowd("GET", null); return m.Success && a.Code == 200 && a.Body.Contains("Pregunta al coro") && !a.Body.Contains("123456") && Ask("GET", "/api/botones", null, new Dictionary<string, string>()).Code == 401; });
        Test("preguntas: llega como texto, y hay que esperar entre una y otra", () => { var a = crowd("POST", "{\"texto\":\"<b>¿Hora?</b>\n\u0007\",\"nombre\":\"Ana\"}"); var b = crowd("POST", "{\"texto\":\"otra más\"}"); return a.Code == 200 && b.Code == 400 && Shows(pr, "Ana") && !Shows(pr, "otra más"); });
        Test("preguntas: no sale en pantalla hasta que la eliges, y se quita", () => { Func<string> up = () => Json.Str(Get("/grafico/estado").Data, "dice"); bool a = up() == ""; Tell(pr, "que", "saca", "n", 1); bool b = up() == "<b>¿Hora?</b>"; Tell(pr, "que", "calla"); return a && b && up() == ""; });
        Test("preguntas: el código QR sale en OBS y al cerrar se quita", () => { Tell(pr, "que", "qr"); bool a = Json.Str(Over("qr"), "png").StartsWith("data:image/png") && Json.Str(Over("qr"), "texto") == "Pregunta al coro"; Tell(pr, "que", "cierra"); return a && Over("qr") == null && crowd("GET", null).Code == 404; });
        AddButton("Cin", "cinta", "2\nHola a todos\nGracias"); string ci = Util("Cin");
        Test("texto en movimiento: se pone, se añade y se quita una frase", () => { Tell(ci, "que", "ver"); bool a = Lit("General", "Cin") && Json.Str(Over("cinta"), "v") == "2"; string n = Json.Str(Over("cinta"), "n"); Tell(ci, "que", "mas", "texto", "Última\nhora"); bool b = Json.Str(Over("cinta"), "n") != n && Get("/grafico/estado").Body.Contains("Última hora"); bool c = Tell(ci, "que", "menos", "n", 0, "era", "otra").Code == 400 && Tell(ci, "que", "menos", "n", 0, "era", "Hola a todos").Code == 200; Tell(ci, "que", "ver"); return a && b && c && Over("cinta") == null; });
        string id = ""; using (var bmp = new System.Drawing.Bitmap(4, 4)) using (var ms = new MemoryStream()) { bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); id = Json.Str(Editor("POST", "imagen", "data:image/png;base64," + Convert.ToBase64String(ms.ToArray())).Data, "nombre"); }
        AddButton("Pat", "patrocinadores", "3\nbd\n12\n" + id + "|Panadería\n0123456789abcdef|Bar"); string pa = Util("Pat");
        Test("patrocinadores: rotan y se cuenta el tiempo que se ven", () => { Tell(pa, "que", "ver"); bool a = Json.Str(Over("patro"), "id") == id; for (int i = 0; i < 16; i++) { Over("patro"); Thread.Sleep(200); } bool b = Json.Str(Over("patro"), "id") == "0123456789abcdef"; var rows = Program.Items(Get("/api/util/" + pa).Data, "filas"); return a && b && Json.Str(rows.Find(r => Json.Str(r, "v") == "Panadería"), "s").TrimStart('2', '3') == " s" && Json.Str(rows.Find(r => Json.Str(r, "v") == "Bar"), "c") == "aire"; });
        Test("patrocinadores: el logo se sirve, otra imagen no, y los tiempos se ponen a cero", () => { bool a = Get("/grafico/logo/" + id).Body.Contains("data:image/png") && Get("/grafico/logo/aaaaaaaaaaaaaaaa").Code == 404; Tell(pa, "que", "ver"); Tell(pa, "que", "cero"); return a && Over("patro") == null && Shows(pa, "\"0 s\""); });
        AddButton("Ret", "retardo", ""); AddButton("Baj", "bajamusica", "Micro\nIntro\n2"); string re = Util("Ret");
        Test("voz e imagen: se retrasa el sonido y vuelve a cero", () => { bool a = Shows(re, "Micro: 0 ms"); Tell(re, "que", "mas", "cual", "Micro", "n", 50); Tell(re, "que", "mas", "cual", "Micro", "n", -10); bool b = obs.Offset == 40 && Shows(re, "Micro: 40 ms"); Tell(re, "que", "cero", "cual", "Micro"); return a && b && obs.Offset == 0 && Tell(re, "que", "mas", "cual", "Otra", "n", 5).Code == 400; });
        Test("la música baja al hablar: crea el filtro, se enciende y se quita", () => { Press("General", "Baj"); bool a = obs.DuckAt == "Intro/compressor_filter" && Json.Str(obs.Duck, "sidechain_source") == "Micro" && Until(3, () => Lit("General", "Baj")); Press("General", "Baj"); return a && !obs.DuckOn && Until(3, () => !Lit("General", "Baj")); });
        AddButton("Pu", "puesto", ""); AddButton("Ic", "intercom", ""); AddButton("Lis", "listaequipo", "Micros\nTarjetas"); AddButton("Pla", "planos", "obs:Juego|Saludo\nCámara|Detalle\nJuego|Cierre"); AddButton("Gra", "grabaintercom", "");
        Func<string, string, string, string> hi = (p, cam, who) => "{\"pin\":\"123456\",\"telefono\":\"" + p + "\",\"camara\":\"" + cam + "\",\"nombre\":\"" + who + "\"}";
        using (var ana = new Seat(Port, "/api/puesto", hi(Phone, "obs:Juego", "Ana"), false)) using (var luis = new Seat(Port, "/api/puesto", hi(Other, "equipo", "Luis"), false))
        {
            Until(4, () => ana["camara"] != "" && luis["camara"] != ""); string li = Util("Lis"), pl = Util("Pla");
            Func<Seat, string, string> mail = (s, k) => Json.Str(Json.Obj(s.Now, "correo"), k);
            Test("mensajes: llega a todos menos a quien lo escribe, con su nombre", () => { Tell("mensajes", "que", "manda", "a", "", "texto", "Cinco minutos"); return Until(2, () => mail(luis, "texto") == "Cinco minutos" && mail(luis, "quien") == "Ana") && Json.Obj(ana.Now, "correo") == null; });
            Test("mensajes: a una persona, sin decir la clave de su teléfono", () => { var b = Get("/api/util/mensajes").Body; string to = Regex.Match(b, "\"v\":\"Luis\"[^}]*\"q\":\\{\"que\":\"para\",\"a\":\"(\\d+)\"").Groups[1].Value; bool a = to != "" && Tell("mensajes", "que", "manda", "a", to, "texto", "Baja el eco").Code == 200 && Until(2, () => mail(luis, "texto") == "Baja el eco"); return a && !Regex.IsMatch(Get("/api/util/mensajes").Body, "[0-9a-f]{32}") && Tell("mensajes", "que", "manda", "a", "99", "texto", "x").Code == 400 && Tell("mensajes", "que", "manda", "a", "", "texto", " ").Code == 400; });
            Test("lista: todos la ven, con quién marcó cada punto, y se enciende al acabar", () => { Tell(li, "que", "marca", "cual", "Micros", "si", true); bool a = Shows(li, "Ana, ") && !Lit("General", "Lis"); Tell(li, "que", "marca", "cual", "Tarjetas", "si", true); bool b = Lit("General", "Lis"); Tell(li, "que", "cero"); return a && b && !Lit("General", "Lis") && Tell(li, "que", "marca", "cual", "Otra", "si", true).Code == 400; });
            Test("planos: cada puesto ve el suyo y cuántos faltan", () => { Func<string, string> mine = k => Json.Str(Json.Obj(ana.Now, "planos"), k); bool z = Json.Obj(ana.Now, "planos") == null; Tell(pl, "que", "ir", "n", 0); bool a = Until(2, () => mine("ahora") == "Saludo" && mine("sigue") == "Cierre" && mine("faltan") == "2"); Tell(pl, "que", "ir", "n", 1); bool b = Until(2, () => mine("ahora") == "" && mine("faltan") == "1") && Json.Obj(luis.Now, "planos") == null; Tell(pl, "que", "ir", "n", 2); bool c = Until(2, () => mine("ahora") == "Cierre" && mine("faltan") == "-1"); Tell(pl, "que", "fin"); return z && a && b && c && Until(2, () => Json.Obj(ana.Now, "planos") == null); });
            Test("grabar el intercom: todos ven el aviso y las voces quedan en un WAV", () =>
            {
                bool a = !(bool)ana.Now["graba"] && Press("General", "Gra").Code == 200 && Until(2, () => (bool)ana.Now["graba"] && (bool)luis.Now["graba"]); luis.Speak(12000, 25); Thread.Sleep(500); Press("General", "Gra"); bool b = Until(2, () => !(bool)ana.Now["graba"]);
                var f = Directory.GetFiles(Path.Combine(Dir, "intercom")); var w = File.ReadAllBytes(f[0]); int top = 0, loud = 0; for (int i = 44; i + 1 < w.Length; i += 2) { int s = Math.Abs((int)BitConverter.ToInt16(w, i)); top = Math.Max(top, s); if (s > 11000) loud++; }
                return a && b && f.Length == 1 && Encoding.ASCII.GetString(w, 0, 4) == "RIFF" && BitConverter.ToInt32(w, 40) == w.Length - 44 && BitConverter.ToInt32(w, 24) == 24000 && top == 12000 && loud > 22000 && loud <= 24000;
            });
        }
        string home = Path.Combine(Dir, "buscar"); Directory.CreateDirectory(Path.Combine(home, "Año")); foreach (string f in new[] { "Canción nueva.txt", "Año\\Guion canción.docx", "cancion.exe", "cancion.bat", "cancion.lnk" }) File.WriteAllText(Path.Combine(home, f), "x");
        AddButton("Bus", "buscador", ""); string bu = Util("Bus");
        Test("buscador: encuentra sin acentos y no enseña programas ni scripts de tus carpetas", () => { Get("/api/util/" + bu); bool a = Until(4, () => !Shows(bu, "Preparando")); var b = Tell(bu, "que", "busca", "texto", "CANCION").Body; return a && b.Contains("Canción nueva.txt") && b.Contains("Guion canción.docx") && !b.Contains(".exe") && !b.Contains(".bat") && !b.Contains(".lnk") && !b.Contains("buscar\\\\"); });
        Test("buscador: abre lo elegido, y solo lo que salió en la lista", () => { string one = Regex.Match(Get("/api/util/" + bu).Body, "nueva.txt[^]]*\"cual\":\"([^\"]+)\"").Groups[1].Value; return Tell(bu, "que", "abre", "cual", one).Code == 200 && File.ReadAllText(Path.Combine(Dir, "abierto.txt")).EndsWith("Canción nueva.txt") && Tell(bu, "que", "abre", "cual", "C:\\Windows\\notepad.exe").Code == 400; });
        Func<string, string, bool, Answer> prof = (q, n, copy) => Editor("POST", "perfiles", Json.Write(new Dictionary<string, object> { { "que", q }, { "nombre", n }, { "copia", copy } }));
        Test("perfiles: se crea uno vacío y otro copiado, sin nombres raros", () => prof("nuevo", "Deportes", false).Code == 200 && prof("nuevo", "Copia", true).Code == 200 && prof("nuevo", "deportes", false).Code == 400 && prof("nuevo", "..\\x", false).Code == 400 && Editor("GET", "perfiles", null).Body.Contains("\"actual\":\"Principal\""));
        Test("perfiles: un botón cambia todas las páginas, y vuelve sin perder nada", () => { AddButton("Dep", "perfil", "Deportes"); string was = Get("/api/botones").Body.Replace(Json.Str(Get("/api/botones").Data, "version"), ""); var a = Press("General", "Dep"); bool b = a.Code == 200 && !Get("/api/botones").Body.Contains("Cuenta 1") && Lit("General", "Volver") == false; Press("General", "Volver"); return b && Get("/api/botones").Body.Replace(Json.Str(Get("/api/botones").Data, "version"), "") == was && Lit("General", "Dep") == false; });
        Test("perfiles: el que se usa no se elimina, y uno que ya no existe lo dice", () => { Config(); bool a = prof("borrar", "Principal", false).Code == 400 && prof("borrar", "Deportes", false).Code == 200; var b = Press("General", "Dep"); return a && b.Code == 400 && b.Body.Contains("ya no existe"); });
        Test("entrada con QR: hay uno por función, y no se inventa ninguna", () => Editor("GET", "entrada/camara-3", null).Body.Contains("data:image/png") && Editor("GET", "entrada/direccion", null).Code == 200 && Editor("GET", "entrada/jefe", null).Code == 400 && Editor("GET", "entrada/camara-x", null).Code == 400);
        Test("con función: tiene los mensajes y la lista del equipo, pero no lo demás", () =>
        {
            Func<string, bool> give = f => Editor("POST", "telefonos", "{\"id\":\"" + Sha(Phone) + "\",\"funcion\":\"" + f + "\"}").Code == 200; string li = Tool.Key("listaequipo", "Micros\nTarjetas"), vo = Tool.Key("votacion", "micanal\n¿Qué jugamos?\nCarreras\nFútbol"), pe = Tool.Key("perfil", "Deportes");
            bool a = give("camara") && Get("/api/util/mensajes").Code == 200 && Get("/api/util/" + li).Code == 200 && Get("/api/util/" + vo).Code == 400 && Get("/api/util/" + pe).Code == 400; bool b = give("direccion") && Get("/api/util/" + vo).Code == 200 && Get("/api/util/" + pe).Code == 400 && Get("/api/util/" + bu).Code == 400; bool c = give("presentador") && Get("/api/util/mensajes").Code == 400; return give("") && a && b && c;
        });
        obs.Stop();
    }
    static string Sha(string p) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(p))).Replace("-", "").ToLowerInvariant(); }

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

// Lo justo de un ATEM de 25 cuadros por segundo, con dos entradas más, una macro, un DSK y una salida auxiliar.
class FakeAtem
{
    public volatile string Last = ""; public readonly List<string> Log = new List<string>();
    readonly Socket s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    EndPoint who; int id, seen; public volatile bool Fair;
    readonly byte[] kind = new byte[4], place = new byte[20], fill = new byte[2]; // tipo, colocación y fuente del Key
    void Key() { Tell("KeBP", 0, 0, kind[0], 0, 1, 0, fill[0], fill[1], 0, 0, 0, 0); var d = new byte[60]; place.CopyTo(d, 4); Tell("KeDV", d); }
    void Sound(byte hi, byte lo, byte mode, byte up, byte down) { Tell("AMIP", hi, lo, 0, 0, 0, 0, 0, 0, mode, 0, up, down, 0, 0, 0, 0); }
    void Fader(byte mode, byte[] db) { var d = new byte[52]; d[0] = 5; d[1] = 0x15; new byte[] { 255, 255, 255, 255, 255, 255, 1, 0 }.CopyTo(d, 8); db.CopyTo(d, 44); d[48] = 7; d[49] = mode; Tell("FASP", d); }
    readonly Dictionary<int, byte[]> levels = new Dictionary<int, byte[]>();

    public FakeAtem()
    {
        s.IOControl(-1744830452, new byte[4], null);
        s.Bind(new IPEndPoint(IPAddress.Loopback, 9910));
        new Thread(delegate() { try { while (true) Turn(); } catch (Exception) { } }) { IsBackground = true }.Start();
    }
    public void Stop() { s.Close(); }

    void Raw(int flags, int ack, int n, byte[] p)
    {
        var b = new byte[12 + p.Length]; b[0] = (byte)(flags << 3 | b.Length >> 8); b[1] = (byte)b.Length; b[2] = 0x80; b[3] = 1;
        b[4] = (byte)(ack >> 8); b[5] = (byte)ack; b[10] = (byte)(n >> 8); b[11] = (byte)n; p.CopyTo(b, 12); s.SendTo(b, who);
    }
    void Tell(string name, params byte[] d) { var p = new byte[8 + d.Length]; p[1] = (byte)p.Length; Encoding.ASCII.GetBytes(name, 0, 4, p, 4); d.CopyTo(p, 8); Raw(1, 0, ++id, p); }
    public void Light(byte source, byte state) { Tell("TlSr", 0, 1, 0, source, state, 0, 0, 0); }
    readonly byte[] chroma = new byte[22]; void Chroma() { var d = new byte[24]; chroma.CopyTo(d, 2); Tell("KACk", d); }
    void Still(byte n, string name) { var d = new byte[24 + Math.Max(4, name.Length)]; d[3] = n; d[4] = 1; d[23] = (byte)name.Length; Encoding.ASCII.GetBytes(name).CopyTo(d, 24); Tell("MPfe", d); }
    void Input(byte n) { var d = new byte[36]; d[1] = n; Encoding.ASCII.GetBytes("Cam " + n, 0, 5, d, 2); d[34] = 1; d[35] = 1; Tell("InPr", d); }

    void Turn()
    {
        if (!s.Poll(400000, SelectMode.SelectRead)) { if (who != null && seen >= 0) Raw(1, 0, ++id, new byte[0]); return; }
        var b = new byte[2048]; EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n = s.ReceiveFrom(b, ref from), f = b[0] >> 3;
        if ((f & 2) != 0) { who = from; id = 0; seen = -1; Raw(2, 0, 0, new byte[] { 2, 0, 0, 1, 0, 0, 0, 0 }); return; }
        if (seen < 0)
        {
            seen = 0; Tell("_ver", 0, 2, 0, 0x1c); Tell("_top", 1, 9, 1, 1, 0, 1, 0, 0, (byte)(Fair ? 0 : 1), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0); Tell("KeOn", 0, 0, 0, 0); Key();
            if (Fair) { Fader(2, new byte[4]); Tell("FAMP", new byte[20]); }
            else { levels[1] = new byte[] { 2, 0x80, 0 }; levels[1301] = new byte[] { 1, 0x80, 0 }; Sound(0, 1, 2, 0x80, 0); Sound(5, 0x15, 1, 0x80, 0); Tell("AMMO", 0x80, 0, 0, 0, 0, 0, 0, 0); }
            Tell("VidM", 6, 0, 0, 0); Input(1); Input(2); Input(3); Tell("PrgI", 0, 0, 0, 1); Tell("PrvI", 0, 0, 0, 2); Tell("TrSS", 0, 0, 1, 0, 1, 0, 0, 0);
            Tell("TMxP", 0, 25, 0, 0); Tell("DskS", 0, 0, 0, 0, 0, 0, 0, 0); Tell("AuxS", 0, 0, 0, 1); Tell("MRPr", 0, 0, 0xff, 0xff);
            Tell("MPrp", 0, 1, 0, 0, 0, 0, 0, 0); Tell("MPrp", 0, 2, 1, 0, 0, 7, 0, 0, 69, 110, 116, 114, 97, 100, 97, 0); Tell("InCm", 1, 0, 0, 0);
            Tell("CCdP", 1, 1, 13, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0); Tell("CCdP", 1, 0, 3, 0x80, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0);
            Tell("CCdP", 1, 1, 2, 2, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0x15, 0xe0, 0, 5, 0, 0, 0, 0); Tell("CCdP", 1, 1, 5, 3, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0x4e, 0x20, 0, 0, 0, 0);
            Still(0, "Portada"); Still(4, ""); Tell("MPCE", 0, 1, 0, 0); Chroma(); var pic = new byte[36]; pic[0] = 0x0b; pic[1] = 0xc2; Encoding.ASCII.GetBytes("Foto").CopyTo(pic, 2); pic[32] = 4; pic[34] = 1; pic[35] = 1; Tell("InPr", pic);
        }
        if ((f & 1) == 0) return;
        int num = b[10] << 8 | b[11]; Raw(16, num, 0, new byte[0]);
        if (num <= seen) return; seen = num;
        string name = Encoding.ASCII.GetString(b, 16, 4), data = BitConverter.ToString(b, 20, n - 20);
        lock (Log) Log.Add(name + " " + data); Last = name + " " + data;
        if (name == "CPgI") Tell("PrgI", 0, 0, b[22], b[23]);
        else if (name == "CAMI") { var l = levels[b[22] << 8 | b[23]]; if ((b[20] & 1) != 0) l[0] = b[24]; if ((b[20] & 2) != 0) { l[1] = b[26]; l[2] = b[27]; } Sound(b[22], b[23], l[0], l[1], l[2]); }
        else if (name == "CAMM") Tell("AMMO", b[22], b[23], 0, 0, 0, 0, 0, 0);
        else if (name == "CFSP") { if (b[20] == 1) { kind[1] = b[64]; Fader(b[64], new byte[4]); } else Fader(kind[1], new[] { b[60], b[61], b[62], b[63] }); }
        else if (name == "CKeF") { fill[0] = b[22]; fill[1] = b[23]; Key(); }
        else if (name == "CKTp") { kind[0] = b[23]; Key(); }
        else if (name == "CKDV") { Array.Copy(b, 28, place, 0, 20); Key(); }
        else if (name == "CCmd") { var d = new byte[24]; d[0] = b[20]; d[1] = b[21]; d[2] = b[22]; d[3] = b[24]; Array.Copy(b, 26, d, 4, 2); Array.Copy(b, 28, d, 6, 2); Array.Copy(b, 30, d, 8, 2); Array.Copy(b, 36, d, 16, 8); if (d[3] != 0) Tell("CCdP", d); }
        else if (name == "MPSS") Tell("MPCE", b[21], b[22], b[23], 0);
        else if (name == "CACK") { for (int i = 0; i < 11; i++) if (((b[20] << 8 | b[21]) & 1 << i) != 0) { chroma[i * 2] = b[24 + i * 2]; chroma[i * 2 + 1] = b[25 + i * 2]; } Chroma(); }
        else if (name == "CKOn") Tell("KeOn", 0, b[21], b[22], 0);
        else if (name == "MAct") { if (b[22] == 0) Tell("MRPr", 1, 0, b[20], b[21]); else Tell("MRPr", 0, 0, 0xff, 0xff); }
        else if (name == "CTMx") Tell("TMxP", 0, b[21], 0, 0);
        else if (name == "CTPs") { bool end = (b[22] << 8 | b[23]) == 10000; Tell("TrPs", 0, (byte)(end ? 0 : 1), 10, 0, end ? (byte)0 : b[22], end ? (byte)0 : b[23], 0, 0); }
        else if (name == "CAuS") Tell("AuxS", b[21], 0, b[22], b[23]);
        else if (name == "DDsA") Tell("DskS", b[21], b[22], 0, 0, 0, 0, 0, 0);
    }
}

// Un teléfono con una conexión en vivo: guarda lo último que le llega.
class Seat : IDisposable
{
    readonly ClientWebSocket w = new ClientWebSocket();
    public volatile Dictionary<string, object> Now = new Dictionary<string, object>(); public volatile int Bytes, Top, Big, Texts;
    public void Raw(byte[] b) { lock (w) w.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Binary, true, CancellationToken.None).Wait(3000); } public volatile string Frame = "";
    public readonly HashSet<int> From = new HashSet<int>();
    // Voz: trozos de 40 milisegundos, como los del teléfono.
    public void Speak(short v, int blocks) { var b = new byte[1920]; for (int i = 0; i < b.Length; i += 2) BitConverter.GetBytes(v).CopyTo(b, i); while (blocks-- > 0) { lock (w) w.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Binary, true, CancellationToken.None).Wait(3000); Thread.Sleep(40); } }
    public Seat(int port, string path, string hello, bool ack) : this(port, path, hello, ack, false) { }
    public Seat(int port, string path, string hello, bool ack, bool safe)
    {
        w.ConnectAsync(new Uri((safe ? "wss" : "ws") + "://127.0.0.1:" + port + path), CancellationToken.None).Wait(5000);
        Send(hello);
        // Como el teléfono de verdad, dice cada poco que sigue ahí.
        if (!ack) new Thread(delegate() { try { while (true) { Thread.Sleep(1500); Send("p"); } } catch (Exception) { } }) { IsBackground = true }.Start();
        new Thread(delegate()
        {
            try
            {
                var buf = new byte[65536];
                while (true)
                {
                    int n = 0; WebSocketReceiveResult r;
                    do { r = w.ReceiveAsync(new ArraySegment<byte>(buf, n, buf.Length - n), CancellationToken.None).Result; n += r.Count; } while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    if (r.MessageType == WebSocketMessageType.Text) Now = Json.Parse(Encoding.UTF8.GetString(buf, 0, n));
                    else { Bytes += n; Big = n; Texts++; if (!ack && n > 1) lock (From) From.Add(BitConverter.ToInt16(buf, 0)); Frame = Encoding.UTF8.GetString(buf, 0, Math.Min(n, 100)); for (int i = 2; i + 1 < n; i += 2) Top = Math.Max(Top, Math.Abs((int)BitConverter.ToInt16(buf, i))); }
                    if (ack) Send("k");
                }
            }
            catch (Exception) { }
        }) { IsBackground = true }.Start();
    }
    public void Send(string t) { lock (w) w.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(t)), WebSocketMessageType.Text, true, CancellationToken.None).Wait(3000); }
    public string this[string k] { get { return Json.Str(Now, k); } }
    public void Dispose() { w.Abort(); }
}

// Lo justo de OBS (obs-websocket 5) para estas pruebas.
// Lo justo del chat de Twitch: acepta a quien entra y manda las líneas que se le digan.
class FakeChat : IDisposable
{
    readonly TcpListener port; Stream who; public volatile bool Ready;
    public FakeChat() : this(6667) { }
    public FakeChat(int n)
    {
        port = new TcpListener(IPAddress.Loopback, n);
        port.Start();
        new Thread(delegate() { try { while (true) { var c = port.AcceptTcpClient(); var s = c.GetStream(); var b = new byte[2000]; string got = ""; while (!got.Contains("JOIN")) got += Encoding.ASCII.GetString(b, 0, s.Read(b, 0, b.Length)); who = s; Line("@x=1 :tmi.twitch.tv ROOMSTATE #micanal"); Ready = true; } } catch (Exception) { } }) { IsBackground = true }.Start();
    }
    public void Line(string t) { var b = Encoding.UTF8.GetBytes(t + "\r\n"); who.Write(b, 0, b.Length); who.Flush(); }
    public void Say(string login, string id, string text) { Line("@display-name=" + login + ";id=" + id + " :" + login + "!x PRIVMSG #micanal :" + text); }
    public void Dispose() { port.Stop(); if (who != null) who.Close(); }
}

class FakeObs
{
    public List<string> Scenes = new List<string> { "Final", "Cámara", "Juego" }; // OBS las da de abajo arriba
    public volatile string Scene = "Juego", Preview = "Juego";
    public volatile bool Studio, Recording, Live, Muted, Empty;
    public double Volume = 1, Free = 200000;
    public volatile string Media = "", Text = "x", Shot = "";
    public volatile bool Buffer, DuckOn; public volatile string Saved = "", Cursor = "", Fit = "", DuckAt = ""; public volatile Dictionary<string, object> Clip, Duck; public volatile int Offset; int saves; DateTime shown = DateTime.MinValue;
    public string Url = "", Wide = ""; public List<string> Placed = new List<string>();
    public volatile bool FilterOn, Logo; public volatile int Reloads, Pictures;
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
            if (input == "MiDeck gráficos" || Json.Str(q, "sourceName") == "MiDeck gráficos")
            {
                var set = Json.Obj(q, "inputSettings");
                if (t == "CreateInput") { if (Url != "" || !Scenes.Contains(scene)) { ok = false; return null; } Url = Json.Str(set, "url"); Wide = Json.Str(set, "width"); Placed.Add(scene); return D("sceneItemId", 9); }
                if (Url == "") { ok = false; return null; }
                if (t == "SetInputSettings") { Url = Json.Str(set, "url"); return D(); }
                if (t == "GetInputSettings") return D("inputSettings", D("url", Url));
                if (t == "GetSceneItemId") { ok = Placed.Contains(scene); return D("sceneItemId", 9); }
                if (t == "CreateSceneItem") { Placed.Add(scene); return D("sceneItemId", 9); }
                ok = false; return null;
            }
            if (t == "GetVideoSettings") return D("baseWidth", 1280, "baseHeight", 720);
            if (t == "GetReplayBufferStatus") return D("outputActive", Buffer);
            if (t == "SaveReplayBuffer") { ok = Buffer; Saved = "C:/rep" + ++saves + ".mp4"; return D(); }
            if (t == "GetLastReplayBufferReplay") { ok = Buffer; return D("savedReplayPath", Saved); }
            if (t == "CreateScene") { Scenes.Add(scene); return D(); }
            if (t == "SetSceneItemTransform") { Fit = Json.Str(Json.Obj(q, "sceneItemTransform"), "boundsWidth"); return D(); }
            if (input == "MiDeck repetición vídeo")
            {
                if (t == "CreateInput" || t == "SetInputSettings") { Clip = Json.Obj(q, "inputSettings"); shown = DateTime.MinValue; return D("sceneItemId", 5); }
                if (t == "GetMediaInputStatus") { if (Scene == "MiDeck repetición" && shown == DateTime.MinValue) shown = DateTime.UtcNow; return D("mediaDuration", 20000, "mediaState", shown != DateTime.MinValue && (DateTime.UtcNow - shown).TotalSeconds > 1.2 ? "OBS_MEDIA_STATE_ENDED" : "OBS_MEDIA_STATE_PLAYING"); }
                if (t == "SetMediaInputCursor") { Cursor = Json.Str(q, "mediaCursor"); return D(); }
                ok = Clip != null; return D();
            }
            if (Json.Str(q, "filterName").StartsWith("MiDeck"))
            {
                if (t == "CreateSourceFilter") { Duck = Json.Obj(q, "filterSettings"); DuckOn = true; DuckAt = Json.Str(q, "sourceName") + "/" + Json.Str(q, "filterKind"); return D(); }
                if (t == "SetSourceFilterEnabled") DuckOn = (bool)q["filterEnabled"];
                ok = Duck != null && DuckAt.StartsWith(Json.Str(q, "sourceName") + "/"); return D("filterEnabled", DuckOn);
            }
            if (t == "GetInputAudioSyncOffset") { ok = input == "Micro"; return D("inputAudioSyncOffset", Offset); }
            if (t == "SetInputAudioSyncOffset") { ok = input == "Micro"; Offset = Convert.ToInt32(q["inputAudioSyncOffset"]); return D(); }
            if (input != "" && Array.IndexOf(new[] { "Micro", "Intro", "Rótulo", "Alertas" }, input) < 0) { ok = false; return null; }
            switch (t)
            {
                case "GetRecordStatus": return D("outputActive", Recording, "outputPaused", false, "outputTimecode", "00:00:05.000");
                case "GetStreamStatus": return D("outputActive", Live, "outputTimecode", "00:00:05.000", "outputReconnecting", false, "outputSkippedFrames", 0, "outputTotalFrames", 1000, "outputBytes", 0);
                case "GetSourceScreenshot": Pictures++; return D("imageData", "data:image/jpg;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Str(q, "sourceName"))));
                case "GetCurrentProgramScene": return D("currentProgramSceneName", Scene);
                case "GetSceneList": return D("currentProgramSceneName", Scene, "currentPreviewSceneName", Studio ? Preview : null, "scenes", List("sceneName", Scenes));
                case "GetInputList": return D("inputs", new object[] { D("inputName", "Micro", "inputKind", "wasapi_input_capture"), D("inputName", "Imagen", "inputKind", "image_source"), D("inputName", "Intro", "inputKind", "ffmpeg_source"), D("inputName", "Rótulo", "inputKind", "text_gdiplus_v3"), D("inputName", "Alertas", "inputKind", "browser_source") });
                case "GetMediaInputStatus": return D("mediaState", Media == "PLAY" || Media == "RESTART" ? "OBS_MEDIA_STATE_PLAYING" : Media == "PAUSE" ? "OBS_MEDIA_STATE_PAUSED" : "OBS_MEDIA_STATE_STOPPED", "mediaDuration", 60000, "mediaCursor", 1000);
                case "TriggerMediaInputAction": Media = Json.Str(q, "mediaAction").Replace("OBS_WEBSOCKET_MEDIA_INPUT_ACTION_", ""); return D();
                case "GetInputSettings": return D("inputSettings", D("text", Text));
                case "SetInputSettings": Text = Json.Str(Json.Obj(q, "inputSettings"), "text"); return D();
                case "PressInputPropertiesButton": if (Json.Str(q, "propertyName") == "refreshnocache") Reloads++; return D();
                case "GetRecordDirectory": return D("recordDirectory", "D:/Vídeos");
                case "SaveSourceScreenshot": Shot = Json.Str(q, "imageFilePath"); return D();
                case "GetSourceFilterList": return D("filters", Json.Str(q, "sourceName") == "Cámara" ? List("filterName", new[] { "Desenfoque" }) : new object[0]);
                case "GetSourceFilter": if (Json.Str(q, "filterName") != "Desenfoque") ok = false; return D("filterEnabled", FilterOn);
                case "SetSourceFilterEnabled": FilterOn = (bool)q["filterEnabled"]; return D();
                case "GetSceneItemId": if (Json.Str(q, "sourceName") != "Logo") ok = false; return D("sceneItemId", 2);
                case "GetSceneItemEnabled": return D("sceneItemEnabled", Logo);
                case "SetSceneItemEnabled": Logo = (bool)q["sceneItemEnabled"]; return D();
                case "GetInputVolume": if (input != "Micro") ok = false; return D("inputVolumeMul", Volume);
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