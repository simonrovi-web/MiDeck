// MiDeck: convierte un teléfono en un panel de botones para este PC.
// Se compila con Compilar.cmd (usa el compilador de C# 5 incluido en Windows).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class DeckException : Exception { public DeckException(string m) : base(m) { } }

static class Json
{
    public static Dictionary<string, object> Parse(string s)
    {
        return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(s);
    }
    public static string Write(object o) { return new JavaScriptSerializer().Serialize(o); }
    public static string Str(Dictionary<string, object> d, string k)
    {
        object v;
        return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : "";
    }
    public static Dictionary<string, object> Obj(Dictionary<string, object> d, string k)
    {
        object v;
        return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null;
    }
}

static class Keys
{
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);

    static readonly Dictionary<string, byte> Map = Build();
    static readonly HashSet<byte> Extended = new HashSet<byte> {
        0x21,0x22,0x23,0x24,0x25,0x26,0x27,0x28,0x2C,0x2D,0x2E,0x5B,0xAD,0xAE,0xAF,0xB0,0xB1,0xB2,0xB3 };

    static Dictionary<string, byte> Build()
    {
        var m = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase) {
            {"Ctrl",0x11},{"Shift",0x10},{"Alt",0x12},{"Win",0x5B},
            {"Enter",0x0D},{"Esc",0x1B},{"Tab",0x09},{"Espacio",0x20},{"Space",0x20},
            {"Backspace",0x08},{"Supr",0x2E},{"Delete",0x2E},{"Insert",0x2D},
            {"Inicio",0x24},{"Home",0x24},{"Fin",0x23},{"End",0x23},{"RePag",0x21},{"PageUp",0x21},
            {"AvPag",0x22},{"PageDown",0x22},{"Izquierda",0x25},{"Left",0x25},{"Arriba",0x26},{"Up",0x26},
            {"Derecha",0x27},{"Right",0x27},{"Abajo",0x28},{"Down",0x28},
            {"ImprPant",0x2C},{"PrintScreen",0x2C},{"BloqDespl",0x91},{"ScrollLock",0x91},
            {"Silencio",0xAD},{"BajarVolumen",0xAE},{"SubirVolumen",0xAF},
            {"Siguiente",0xB0},{"Anterior",0xB1},{"Detener",0xB2},{"PlayPausa",0xB3} };
        for (char c = 'A'; c <= 'Z'; c++) m[c.ToString()] = (byte)c;
        for (char c = '0'; c <= '9'; c++) m[c.ToString()] = (byte)c;
        for (int i = 1; i <= 24; i++) m["F" + i] = (byte)(0x6F + i);
        for (int i = 0; i <= 9; i++) m["Num" + i] = (byte)(0x60 + i);
        m["NumPunto"] = 0x6E; m["Punto"] = 0xBE; m["Coma"] = 0xBC;
        return m;
    }

    static void Send(byte vk, bool up)
    {
        uint f = (Extended.Contains(vk) ? 1u : 0u) | (up ? 2u : 0u);
        keybd_event(vk, (byte)MapVirtualKey(vk, 0), f, UIntPtr.Zero);
    }

    [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public KeyInput Ki; public int Pad1, Pad2; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, Input[] inputs, int size);

    public static void Type(string text)
    {
        lock (Gate)
        {
            foreach (char c in text.Replace("\r", ""))
            {
                if (c == '\n') { Send(0x0D, false); Send(0x0D, true); }
                else
                {
                    var a = new Input[2];
                    a[0].Type = a[1].Type = 1;
                    a[0].Ki.Scan = a[1].Ki.Scan = c;
                    a[0].Ki.Flags = 4; a[1].Ki.Flags = 6; // Unicode; al soltar, +2
                    SendInput(2, a, Marshal.SizeOf(typeof(Input)));
                }
                Thread.Sleep(2);
            }
        }
    }

    static readonly object Gate = new object();

    public static void Press(string combo)
    {
        var codes = Parse(combo);
        lock (Gate)
        {
            foreach (var c in codes) Send(c, false);
            Thread.Sleep(30);
            for (int i = codes.Count - 1; i >= 0; i--) Send(codes[i], true);
        }
    }

    public static List<byte> Parse(string combo)
    {
        var codes = new List<byte>();
        foreach (var part in combo.Split('+'))
        {
            byte vk;
            if (!Map.TryGetValue(part.Trim(), out vk)) throw new DeckException("Tecla desconocida: " + part.Trim());
            codes.Add(vk);
        }
        return codes;
    }
}

// Volumen y silencio de los dispositivos predeterminados de Windows.
static class Audio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        void Register(IntPtr p);
        void Unregister(IntPtr p);
        void GetChannelCount(out uint n);
        void SetLevel(float db, ref Guid ctx);
        void SetScalar(float v, ref Guid ctx);
        void GetLevel(out float db);
        void GetScalar(out float v);
        void SetChannelLevel(uint c, float db, ref Guid ctx);
        void SetChannelScalar(uint c, float v, ref Guid ctx);
        void GetChannelLevel(uint c, out float db);
        void GetChannelScalar(uint c, out float v);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    static T Use<T>(bool mic, Func<IVolume, T> f)
    {
        object e = null, v = null; IDevice d = null;
        try
        {
            e = new Enumerator();
            ((IEnumerator)e).GetDefaultAudioEndpoint(mic ? 1 : 0, 0, out d);
            var iid = typeof(IVolume).GUID;
            d.Activate(ref iid, 23, IntPtr.Zero, out v);
            return f((IVolume)v);
        }
        catch (COMException) { throw new DeckException(mic ? "No encuentro el micrófono" : "No encuentro la salida de audio"); }
        finally
        {
            if (v != null) Marshal.ReleaseComObject(v);
            if (d != null) Marshal.ReleaseComObject(d);
            if (e != null) Marshal.ReleaseComObject(e);
        }
    }

    public static int Volume() { return Use(false, v => { float x; v.GetScalar(out x); return (int)Math.Round(x * 100); }); }
    public static void SetVolume(int n)
    {
        Use(false, v => { var g = Guid.Empty; v.SetScalar(Math.Max(0, Math.Min(100, n)) / 100f, ref g); return 0; });
    }
    public static bool Muted(bool mic) { return Use(mic, v => { bool m; v.GetMute(out m); return m; }); }
    public static void ToggleMute(bool mic)
    {
        Use(mic, v => { bool m; var g = Guid.Empty; v.GetMute(out m); v.SetMute(!m, ref g); return 0; });
    }
}

static class Sys
{
    [StructLayout(LayoutKind.Sequential)]
    struct Mem { public uint Length, Load; public ulong A, B, C, D, E, F, G; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Mem m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    public static volatile int Cpu;

    public static int Ram()
    {
        var m = new Mem(); m.Length = (uint)Marshal.SizeOf(typeof(Mem));
        GlobalMemoryStatusEx(ref m);
        return (int)m.Load;
    }
    public static void Loop()
    {
        long i0, k0, u0, i, k, u;
        GetSystemTimes(out i0, out k0, out u0);
        while (true)
        {
            Thread.Sleep(1500);
            GetSystemTimes(out i, out k, out u);
            long total = (k - k0) + (u - u0); // el tiempo de kernel ya incluye el inactivo
            if (total > 0) Cpu = (int)Math.Round(100.0 * (total - (i - i0)) / total);
            i0 = i; k0 = k; u0 = u;
        }
    }
}

// Cliente mínimo de obs-websocket 5 (incluido en OBS 28 o posterior).
class Obs
{
    ClientWebSocket ws;
    readonly object gate = new object();
    int nextId;
    public volatile bool Connected;
    public volatile bool Recording;
    public volatile bool Streaming;
    public volatile string Scene = "";
    public volatile HashSet<string> Muted = new HashSet<string>();
    string lastError = "";

    public void Loop()
    {
        while (true)
        {
            try
            {
                lock (gate)
                {
                    if (ws == null) Connect();
                    Refresh();
                }
                if (!Connected) { Connected = true; lastError = ""; Console.WriteLine("OBS conectado."); }
            }
            catch (Exception e)
            {
                lock (gate) Drop();
                var de = e as DeckException;
                string msg = de != null ? de.Message : "";
                if (msg != "" && msg != lastError) Console.WriteLine("OBS: " + msg);
                lastError = msg;
                Thread.Sleep(3000);
            }
            Thread.Sleep(700);
        }
    }

    void Drop()
    {
        if (Connected) Console.WriteLine("OBS desconectado.");
        Connected = false; Recording = false; Streaming = false; Scene = "";
        Muted = new HashSet<string>();
        if (ws != null) { ws.Dispose(); ws = null; }
    }

    void Connect()
    {
        var cfg = Json.Obj(Program.Config, "obs");
        string url = Json.Str(cfg, "direccion");
        if (url == "") url = "ws://127.0.0.1:4455";
        ws = new ClientWebSocket();
        using (var cts = new CancellationTokenSource(3000)) ws.ConnectAsync(new Uri(url), cts.Token).GetAwaiter().GetResult();
        var hello = Json.Obj(Receive(), "d");
        var id = new Dictionary<string, object> { { "rpcVersion", 1 }, { "eventSubscriptions", 0 } };
        var auth = Json.Obj(hello, "authentication");
        if (auth != null)
        {
            string secret = Hash(Json.Str(cfg, "clave") + Json.Str(auth, "salt"));
            id["authentication"] = Hash(secret + Json.Str(auth, "challenge"));
        }
        Transmit(new Dictionary<string, object> { { "op", 1 }, { "d", id } });
        try
        {
            if (Json.Str(Receive(), "op") != "2") throw new DeckException("no aceptó la conexión");
        }
        catch (DeckException)
        {
            if (auth != null) throw new DeckException("la clave de config.json no es correcta");
            throw;
        }
    }

    static string Hash(string s)
    {
        using (var h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(s)));
    }

    void Transmit(object o)
    {
        var b = Encoding.UTF8.GetBytes(Json.Write(o));
        using (var cts = new CancellationTokenSource(3000))
            ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();
    }

    Dictionary<string, object> Receive()
    {
        var buf = new byte[8192];
        using (var cts = new CancellationTokenSource(3000))
        using (var ms = new MemoryStream())
        {
            while (true)
            {
                var r = ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token).GetAwaiter().GetResult();
                if (r.MessageType == WebSocketMessageType.Close) throw new DeckException("cerró la conexión");
                ms.Write(buf, 0, r.Count);
                if (r.EndOfMessage) return Json.Parse(Encoding.UTF8.GetString(ms.ToArray()));
            }
        }
    }

    // Devuelve null si OBS rechaza la petición y "quiet" es true.
    Dictionary<string, object> Request(string type, Dictionary<string, object> data, bool quiet)
    {
        string id = (++nextId).ToString();
        var d = new Dictionary<string, object> { { "requestType", type }, { "requestId", id } };
        if (data != null) d["requestData"] = data;
        Transmit(new Dictionary<string, object> { { "op", 6 }, { "d", d } });
        while (true)
        {
            var r = Json.Obj(Receive(), "d");
            if (Json.Str(r, "requestId") != id) continue;
            var st = Json.Obj(r, "requestStatus");
            if (Json.Str(st, "result") == "True") return Json.Obj(r, "responseData") ?? new Dictionary<string, object>();
            if (quiet) return null;
            string why = Json.Str(st, "code") == "600" ? "No existe ese nombre en OBS" : "OBS rechazó la acción";
            throw new DeckException(why);
        }
    }

    void Refresh()
    {
        Recording = Json.Str(Request("GetRecordStatus", null, true), "outputActive") == "True";
        Streaming = Json.Str(Request("GetStreamStatus", null, true), "outputActive") == "True";
        Scene = Json.Str(Request("GetCurrentProgramScene", null, true), "currentProgramSceneName");
        var muted = new HashSet<string>();
        foreach (var b in Program.Buttons())
        {
            string v = Json.Str(b, "valor");
            if (Json.Str(b, "tipo") != "obs" || !v.StartsWith("silenciar:")) continue;
            string name = v.Substring(10);
            var r = Request("GetInputMute", new Dictionary<string, object> { { "inputName", name } }, true);
            if (Json.Str(r, "inputMuted") == "True") muted.Add(name);
        }
        Muted = muted;
    }

    // Nombres de escenas y fuentes de audio, para el editor.
    public Dictionary<string, object> Names()
    {
        var scenes = new List<string>(); var inputs = new List<string>();
        if (Connected) lock (gate)
        {
            try
            {
                if (ws != null)
                {
                    Collect(Request("GetSceneList", null, true), "scenes", "sceneName", scenes);
                    Collect(Request("GetInputList", null, true), "inputs", "inputName", inputs);
                }
            }
            catch (Exception) { Drop(); }
        }
        return new Dictionary<string, object> { { "conectado", Connected }, { "escenas", scenes }, { "fuentes", inputs } };
    }

    static void Collect(Dictionary<string, object> r, string list, string key, List<string> to)
    {
        object v;
        if (r == null || !r.TryGetValue(list, out v)) return;
        var e = v as System.Collections.IEnumerable;
        if (e != null) foreach (var o in e) to.Add(Json.Str(o as Dictionary<string, object>, key));
    }

    public void Do(string v)
    {
        if (!Connected) throw new DeckException("OBS no está conectado");
        lock (gate)
        {
            if (ws == null) throw new DeckException("OBS no está conectado");
            try
            {
                if (v == "stream") Request("ToggleStream", null, false);
                else if (v == "grabar") Request("ToggleRecord", null, false);
                else if (v.StartsWith("escena:"))
                    Request("SetCurrentProgramScene", new Dictionary<string, object> { { "sceneName", v.Substring(7) } }, false);
                else if (v.StartsWith("silenciar:"))
                    Request("ToggleInputMute", new Dictionary<string, object> { { "inputName", v.Substring(10) } }, false);
                else throw new DeckException("Acción de OBS desconocida: " + v);
            }
            catch (DeckException) { throw; }
            catch (Exception) { Drop(); throw new DeckException("Se perdió la conexión con OBS"); }
        }
    }

    public bool IsActive(string v)
    {
        if (!Connected) return false;
        if (v == "stream") return Streaming;
        if (v == "grabar") return Recording;
        if (v.StartsWith("escena:")) return Scene == v.Substring(7);
        if (v.StartsWith("silenciar:")) return Muted.Contains(v.Substring(10));
        return false;
    }
}

// Lista de programas del menú Inicio, para el editor.
static class Apps
{
    static object Invoke(object o, string name, System.Reflection.BindingFlags f, params object[] a)
    {
        return o.GetType().InvokeMember(name, f, null, o, a);
    }

    public static List<object> List()
    {
        List<object> res = new List<object>();
        var t = new Thread(delegate()
        {
            try { Read(res); } catch (Exception e) { Console.WriteLine("No se pudo leer la lista de programas: " + e.Message); }
        });
        t.SetApartmentState(ApartmentState.STA); // lo exige el shell de Windows
        t.IsBackground = true;
        t.Start();
        return t.Join(8000) ? res : new List<object>();
    }

    static void Read(List<object> res)
    {
        const System.Reflection.BindingFlags Call = System.Reflection.BindingFlags.InvokeMethod, Get = System.Reflection.BindingFlags.GetProperty;
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var known = new Dictionary<string, string> {
            {"{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.GetEnvironmentVariable("ProgramW6432") ?? ""},
            {"{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? ""},
            {"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", win + "\\System32"},
            {"{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", win + "\\SysWOW64"},
            {"{F38BF404-1D43-42F2-9305-67DE0B28FC23}", win} };
        var shell = Activator.CreateInstance(System.Type.GetTypeFromProgID("Shell.Application"));
        var items = Invoke(Invoke(shell, "NameSpace", Call, "shell:AppsFolder"), "Items", Call);
        int n = (int)Invoke(items, "Count", Get);
        for (int i = 0; i < n; i++)
        {
            var it = Invoke(items, "Item", Call, i);
            string name = (string)Invoke(it, "Name", Get), id = (string)Invoke(it, "Path", Get), value = null;
            foreach (var k in known) if (id.StartsWith(k.Key, StringComparison.OrdinalIgnoreCase)) value = k.Value + id.Substring(k.Key.Length);
            if (value == null) value = id.Contains("://") || (id.Length > 2 && id[1] == ':') ? id : "shell:AppsFolder\\" + id;
            res.Add(new Dictionary<string, object> { { "nombre", name.Trim() }, { "valor", value } });
        }
    }
}

static class Program
{
    class Req { public string Method, Path, Pin = "", Host = "", Version = "", Editor = "", Body = "", Ip; public bool Local; }
    static int port;
    static volatile string version = "";
    static readonly object saveGate = new object();
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    public static volatile Dictionary<string, object> Config;
    static readonly Obs Obs = new Obs();
    static string pin;

    class Fails { public int Count; public DateTime Until; }
    static readonly Dictionary<string, Fails> fails = new Dictionary<string, Fails>();

    static void LoadConfig()
    {
        try
        {
            string text = File.ReadAllText(Path.Combine(Dir, "config.json"), Encoding.UTF8);
            var c = Json.Parse(text);
            if (c == null || !(c.ContainsKey("paginas") || c.ContainsKey("botones"))) throw new Exception("falta \"paginas\"");
            Config = c;
            version = Hash(text);
        }
        catch (Exception e) { throw new DeckException("Error en config.json: " + e.Message); }
    }

    static string Hash(string s)
    {
        using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)), 0, 8).Replace("-", "");
    }

    static void CheckAction(string t, object value)
    {
        string v = value as string ?? "";
        if (t == "microfono" || t == "bloquear") return;
        if (t == "macro")
        {
            var steps = value as System.Collections.IEnumerable;
            if (steps == null || value is string) throw new DeckException("la macro no tiene pasos");
            int n = 0, wait = 0, ms;
            foreach (var o in steps)
            {
                n++;
                string s = o as string ?? "";
                int k = s.IndexOf(':');
                string kind = k < 0 ? s : s.Substring(0, k), arg = k < 0 ? "" : s.Substring(k + 1);
                if (kind == "macro") throw new DeckException("una macro no puede contener otra");
                if (kind != "esperar") { CheckAction(kind, arg); continue; }
                if (!int.TryParse(arg, out ms) || ms < 0 || (wait += ms) > 6000) throw new DeckException("las esperas deben sumar como mucho 6000 ms");
            }
            if (n == 0) throw new DeckException("la macro no tiene pasos");
            return;
        }
        if (t != "teclas" && t != "texto" && t != "abrir" && t != "obs") throw new DeckException("acción desconocida");
        if (v.Trim() == "") throw new DeckException(t == "teclas" ? "falta el atajo" : t == "texto" ? "falta el texto" : t == "abrir" ? "falta el programa o la web" : "falta la acción de OBS");
        if (t == "teclas") Keys.Parse(v);
        if (t == "obs" && v != "stream" && v != "grabar" && !(v.StartsWith("escena:") && v.Length > 7) && !(v.StartsWith("silenciar:") && v.Length > 10))
            throw new DeckException("falta el nombre de la escena o fuente de OBS");
    }

    static void Validate(Dictionary<string, object> c)
    {
        var pages = c == null ? new List<Dictionary<string, object>>() : Items(c, "paginas");
        if (pages.Count == 0) throw new DeckException("Debe haber al menos una página");
        foreach (var p in pages)
            foreach (var b in Items(p, "botones"))
            {
                object v; b.TryGetValue("valor", out v);
                try { CheckAction(Json.Str(b, "tipo"), v); }
                catch (DeckException e) { throw new DeckException("«" + Json.Str(b, "texto") + "» en " + Json.Str(p, "nombre") + ": " + e.Message); }
            }
    }

    static void Save(string text, string from)
    {
        Dictionary<string, object> c;
        try { c = Json.Parse(text); } catch (Exception) { throw new DeckException("Los datos no son válidos"); }
        Validate(c);
        lock (saveGate)
        {
            string file = Path.Combine(Dir, "config.json"), tmp = file + ".tmp";
            if (Hash(File.ReadAllText(file, Encoding.UTF8)) != from)
                throw new DeckException("config.json cambió fuera de esta ventana. Recarga el editor para ver la versión actual.");
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            File.Replace(tmp, file, Path.Combine(Dir, "config.respaldo.json"));
            LoadConfig();
        }
    }

    // El editor decide qué se ejecuta en el PC: solo se atiende desde el propio PC.
    // Host evita ataques de DNS rebinding; la cabecera propia impide que otra web envíe peticiones.
    static string Editor(Req r, ref string type, ref int code)
    {
        if (!r.Local || (r.Host != "127.0.0.1:" + port && r.Host != "localhost:" + port))
        {
            code = 403;
            throw new DeckException("El editor solo se abre en el PC: http://127.0.0.1:" + port + "/editor");
        }
        if (r.Method == "GET" && r.Path == "/editor")
        {
            type = "text/html";
            return File.ReadAllText(Path.Combine(Dir, "editor.html"), Encoding.UTF8);
        }
        if (r.Editor != "1") { code = 403; throw new DeckException("Petición no permitida"); }
        if (r.Method == "GET" && r.Path == "/api/editor/config")
        {
            LoadConfig();
            return Json.Write(new Dictionary<string, object> { { "version", version }, { "config", Config } });
        }
        if (r.Method == "POST" && r.Path == "/api/editor/config")
        {
            Save(r.Body, r.Version);
            return Json.Write(new Dictionary<string, object> { { "version", version } });
        }
        if (r.Method == "GET" && r.Path == "/api/editor/apps") return Json.Write(Apps.List());
        if (r.Method == "GET" && r.Path == "/api/editor/obs") return Json.Write(Obs.Names());
        if (r.Method == "POST" && r.Path == "/api/editor/probar")
        {
            Dictionary<string, object> b;
            try { b = Json.Parse(r.Body); } catch (Exception) { throw new DeckException("Los datos no son válidos"); }
            object v; b.TryGetValue("valor", out v);
            CheckAction(Json.Str(b, "tipo"), v);
            Run(Json.Str(b, "tipo"), v);
            return "{\"ok\":true}";
        }
        code = 404;
        throw new DeckException("No encontrado");
    }

    static List<Dictionary<string, object>> Items(Dictionary<string, object> from, string key)
    {
        var res = new List<Dictionary<string, object>>();
        object v;
        var list = from.TryGetValue(key, out v) ? v as System.Collections.IEnumerable : null;
        if (list != null) foreach (var o in list) { var d = o as Dictionary<string, object>; if (d != null) res.Add(d); }
        return res;
    }

    static List<Dictionary<string, object>> Pages()
    {
        var c = Config;
        // El formato antiguo, con "botones" sueltos, es una sola página.
        return c.ContainsKey("paginas") ? Items(c, "paginas") : new List<Dictionary<string, object>> { c };
    }

    // Todos los botones seguidos: la posición es el número que envía el teléfono.
    public static List<Dictionary<string, object>> Buttons()
    {
        var res = new List<Dictionary<string, object>>();
        foreach (var p in Pages()) res.AddRange(Items(p, "botones"));
        return res;
    }

    static void Run(string t, object value)
    {
        string v = value == null ? "" : value.ToString();
        if (t == "teclas") Keys.Press(v);
        else if (t == "texto") Keys.Type(v);
        else if (t == "obs") Obs.Do(v);
        else if (t == "microfono") Audio.ToggleMute(true);
        else if (t == "bloquear") Sys.LockWorkStation();
        else if (t == "abrir")
        {
            try { using (Process.Start(new ProcessStartInfo(v) { UseShellExecute = true })) { } }
            catch (Exception) { throw new DeckException("No se pudo abrir: " + v); }
        }
        else if (t == "macro")
        {
            var steps = value as System.Collections.IEnumerable;
            if (steps == null || value is string) throw new DeckException("La macro debe ser una lista de pasos");
            int waited = 0;
            foreach (var o in steps)
            {
                string s = o as string ?? "";
                int k = s.IndexOf(':');
                string kind = k < 0 ? s : s.Substring(0, k), arg = k < 0 ? "" : s.Substring(k + 1);
                if (kind == "macro") throw new DeckException("Una macro no puede contener otra");
                if (kind != "esperar") { Run(kind, arg); continue; }
                int ms;
                if (!int.TryParse(arg, out ms) || ms < 0 || (waited += ms) > 6000) throw new DeckException("Las esperas de la macro suman más de 6 segundos");
                Thread.Sleep(ms);
            }
        }
        else throw new DeckException("Tipo de botón desconocido: " + t);
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.Title = "MiDeck";
        bool local = Array.IndexOf(args, "--local") >= 0;
        try { LoadConfig(); }
        catch (DeckException e) { Console.WriteLine(e.Message); if (!local) Console.ReadLine(); return 1; }

        string pinFile = Path.Combine(Dir, "pin.txt");
        if (File.Exists(pinFile)) pin = File.ReadAllText(pinFile).Trim();
        if (string.IsNullOrEmpty(pin) || pin.Length < 6)
        {
            var b = new byte[4];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            pin = (BitConverter.ToUInt32(b, 0) % 1000000).ToString("D6");
            File.WriteAllText(pinFile, pin);
        }

        if (!int.TryParse(Json.Str(Config, "puerto"), out port)) port = 8765;
        var listener = new TcpListener(local ? IPAddress.Loopback : IPAddress.Any, port);
        try { listener.Start(); }
        catch (SocketException)
        {
            Console.WriteLine("El puerto " + port + " está ocupado. ¿MiDeck ya está abierto?");
            if (!local) Console.ReadLine();
            return 1;
        }

        Console.WriteLine("MiDeck está funcionando. Deja esta ventana abierta.\n");
        Console.WriteLine("En el teléfono, abre Edge y escribe:");
        if (local) Console.WriteLine("   http://127.0.0.1:" + port);
        else foreach (var ip in LocalIps()) Console.WriteLine("   http://" + ip + ":" + port);
        Console.WriteLine("\nPIN: " + pin + "\n");

        new Thread(Obs.Loop) { IsBackground = true }.Start();
        new Thread(Sys.Loop) { IsBackground = true }.Start();
        string editor = "http://127.0.0.1:" + port + "/editor";
        Console.WriteLine("Para cambiar los botones, pulsa E o abre en este PC:\n   " + editor + "\n");
        if (!Console.IsInputRedirected && !local)
            new Thread(delegate()
            {
                while (true)
                    if (Console.ReadKey(true).Key == ConsoleKey.E)
                        try { using (Process.Start(new ProcessStartInfo(editor) { UseShellExecute = true })) { } } catch (Exception) { }
            }) { IsBackground = true }.Start();
        while (true)
        {
            var c = listener.AcceptTcpClient();
            ThreadPool.QueueUserWorkItem(delegate { Serve(c); });
        }
    }

    static List<string> LocalIps()
    {
        var res = new List<string>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up) continue;
            var p = n.GetIPProperties();
            bool gw = false;
            foreach (var g in p.GatewayAddresses) if (g.Address.AddressFamily == AddressFamily.InterNetwork) gw = true;
            if (!gw) continue;
            foreach (var a in p.UnicastAddresses)
                if (a.Address.AddressFamily == AddressFamily.InterNetwork) res.Add(a.Address.ToString());
        }
        return res;
    }

    static bool IsPrivate(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return IPAddress.IsLoopback(a) || b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32)
            || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    static string ReadLine(Stream s)
    {
        var sb = new StringBuilder();
        int c;
        while ((c = s.ReadByte()) >= 0 && c != '\n')
        {
            if (c != '\r') sb.Append((char)c);
            if (sb.Length > 8192) throw new IOException();
        }
        return sb.ToString();
    }

    static void Serve(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.ReceiveTimeout = client.SendTimeout = 5000;
                var ip = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
                if (!IsPrivate(ip)) return;
                var s = new BufferedStream(client.GetStream());
                var first = ReadLine(s).Split(' ');
                if (first.Length < 2) return;
                var r = new Req { Method = first[0], Path = first[1].Split('?')[0], Ip = ip.ToString(), Local = IPAddress.IsLoopback(ip) };
                int len = 0;
                for (int i = 0; i < 100; i++)
                {
                    string h = ReadLine(s);
                    if (h == "") break;
                    int k = h.IndexOf(':');
                    if (k < 0) continue;
                    string name = h.Substring(0, k).Trim().ToLowerInvariant(), val = h.Substring(k + 1).Trim();
                    if (name == "x-pin") r.Pin = val;
                    if (name == "host") r.Host = val.ToLowerInvariant();
                    if (name == "x-version") r.Version = val;
                    if (name == "x-editor") r.Editor = val;
                    if (name == "content-length") int.TryParse(val, out len);
                }
                int max = r.Local ? 1 << 20 : 4096;
                using (var ms = new MemoryStream())
                {
                    for (int i = 0, b; i < Math.Min(len, max) && (b = s.ReadByte()) >= 0; i++) ms.WriteByte((byte)b);
                    r.Body = Encoding.UTF8.GetString(ms.ToArray());
                }

                string type = "application/json";
                int code = 200;
                string body;
                try { body = Route(r, ref type, ref code); }
                catch (DeckException e)
                {
                    if (code == 200) code = 400;
                    body = Json.Write(new Dictionary<string, object> { { "error", e.Message } });
                }
                var data = Encoding.UTF8.GetBytes(body);
                var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " X\r\nContent-Type: " + type +
                    "; charset=utf-8\r\nContent-Length: " + data.Length +
                    "\r\nCache-Control: no-store\r\nX-Frame-Options: DENY\r\nConnection: close\r\n\r\n");
                var net = client.GetStream();
                net.Write(head, 0, head.Length);
                net.Write(data, 0, data.Length);
            }
        }
        catch (IOException) { }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
        catch (Exception e) { Console.WriteLine("Error: " + e.Message); }
    }

    static void CheckPin(string given, string ip, ref int code)
    {
        lock (fails)
        {
            Fails f;
            if (!fails.TryGetValue(ip, out f)) fails[ip] = f = new Fails();
            if (f.Until > DateTime.UtcNow) { code = 429; throw new DeckException("Demasiados intentos. Espera un minuto."); }
            if (given == pin) { f.Count = 0; return; }
            code = 401;
            if (given != "" && ++f.Count >= 5) { f.Count = 0; f.Until = DateTime.UtcNow.AddMinutes(1); }
            throw new DeckException("PIN incorrecto");
        }
    }

    static string Route(Req r, ref string type, ref int code)
    {
        string method = r.Method, path = r.Path;
        if (method == "GET" && path == "/iconos.js")
        {
            type = "application/javascript";
            return File.ReadAllText(Path.Combine(Dir, "iconos.js"), Encoding.UTF8);
        }
        if (path == "/editor" || path.StartsWith("/api/editor/")) return Editor(r, ref type, ref code);
        if (method == "GET" && path == "/")
        {
            type = "text/html";
            return File.ReadAllText(Path.Combine(Dir, "index.html"), Encoding.UTF8);
        }
        if (!path.StartsWith("/api/")) { code = 404; throw new DeckException("No encontrado"); }
        CheckPin(r.Pin, r.Ip, ref code);

        if (method == "GET" && path == "/api/botones")
        {
            LoadConfig(); // así basta con recargar la página tras editar config.json
            var pages = new List<object>();
            int id = 0;
            foreach (var p in Pages())
            {
                var res = new List<object>();
                foreach (var b in Items(p, "botones"))
                    res.Add(new Dictionary<string, object> {
                        {"id",id++},{"texto",Json.Str(b,"texto")},{"icono",Json.Str(b,"icono")},{"color",Json.Str(b,"color")},
                        {"obs",Json.Str(b,"tipo")=="obs"},{"confirmar",Json.Str(b,"confirmar")=="True"} });
                pages.Add(new Dictionary<string, object> { { "nombre", Json.Str(p, "nombre") }, { "botones", res } });
            }
            return Json.Write(new Dictionary<string, object> { { "paginas", pages }, { "version", version } });
        }
        if (method == "GET" && path == "/api/estado")
        {
            int vol = -1; bool mute = false, mic = false;
            try { vol = Audio.Volume(); mute = Audio.Muted(false); } catch (DeckException) { }
            try { mic = Audio.Muted(true); } catch (DeckException) { }
            var act = new List<bool>();
            foreach (var b in Buttons())
            {
                string t = Json.Str(b, "tipo");
                act.Add(t == "microfono" ? mic : t == "obs" && Obs.IsActive(Json.Str(b, "valor")));
            }
            return Json.Write(new Dictionary<string, object> { { "version", version }, { "obs", Obs.Connected }, { "activos", act },
                { "volumen", vol }, { "silencio", mute }, { "cpu", Sys.Cpu }, { "ram", Sys.Ram() },
                { "hora", DateTime.Now.ToString("HH:mm") } });
        }
        int n;
        if (method == "POST" && path.StartsWith("/api/volumen/") && int.TryParse(path.Substring(13), out n))
        {
            Audio.SetVolume(n);
            return "{\"ok\":true}";
        }
        if (method == "POST" && path == "/api/silencio") { Audio.ToggleMute(false); return "{\"ok\":true}"; }
        if (method == "POST" && path.StartsWith("/api/pulsar/") && int.TryParse(path.Substring(12), out n))
        {
            // Si el panel cambió, el número podría ser ya el de otro botón.
            if (r.Version != "" && r.Version != version) { code = 409; throw new DeckException("El panel acaba de cambiar"); }
            var list = Buttons();
            if (n < 0 || n >= list.Count) throw new DeckException("Ese botón ya no existe. Recarga la página.");
            object v;
            list[n].TryGetValue("valor", out v);
            Run(Json.Str(list[n], "tipo"), v);
            return "{\"ok\":true}";
        }
        code = 404;
        throw new DeckException("No encontrado");
    }
}
