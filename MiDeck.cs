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
using Microsoft.Win32;
using System.Runtime.CompilerServices;
using Dr = System.Drawing;
using WM = Windows.Media.Control;
using WS = Windows.Storage.Streams;
using WFn = Windows.Foundation;
using WF = System.Windows.Forms;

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

    // Mezclador: volumen de cada programa que usa el audio.
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions
    {
        void GetControl(IntPtr id, int flags, out IntPtr c);
        void GetSimple(IntPtr id, int flags, out IntPtr v);
        void GetEnumerator(out ISessionList list);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionList
    {
        void GetCount(out int n);
        void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        void GetState(out int s);
        void GetDisplayName(out IntPtr s);
        void SetDisplayName(IntPtr s, IntPtr ctx);
        void GetIconPath(out IntPtr s);
        void SetIconPath(IntPtr s, IntPtr ctx);
        void GetGroup(out Guid g);
        void SetGroup(IntPtr g, IntPtr ctx);
        void Register(IntPtr p);
        void Unregister(IntPtr p);
        void GetIdentifier(out IntPtr s);
        void GetInstance(out IntPtr s);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSounds();
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleVolume
    {
        void Set(float v, ref Guid ctx);
        void Get(out float v);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }

    // Recorre las sesiones de audio abiertas. La ruta queda vacía para los sonidos de Windows.
    static void EachSession(Action<string, ISimpleVolume> f)
    {
        object e = null, m = null; IDevice d = null; ISessionList list = null;
        try
        {
            e = new Enumerator();
            ((IEnumerator)e).GetDefaultAudioEndpoint(0, 0, out d);
            var iid = typeof(ISessions).GUID;
            d.Activate(ref iid, 23, IntPtr.Zero, out m);
            ((ISessions)m).GetEnumerator(out list);
            int n; list.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                object s = null;
                try
                {
                    list.GetSession(i, out s);
                    var c = (ISession)s;
                    int state; uint pid; c.GetState(out state);
                    if (state == 2) continue; // el programa ya se cerró
                    bool system = c.IsSystemSounds() == 0;
                    c.GetProcessId(out pid);
                    string path = system ? "" : Front.PathOf(pid);
                    if (system || path != "") f(path, (ISimpleVolume)s);
                }
                catch (COMException) { } // la sesión puede cerrarse mientras se lee
                finally { if (s != null) Marshal.ReleaseComObject(s); }
            }
        }
        catch (COMException) { throw new DeckException("No encuentro la salida de audio"); }
        finally
        {
            if (list != null) Marshal.ReleaseComObject(list);
            if (m != null) Marshal.ReleaseComObject(m);
            if (d != null) Marshal.ReleaseComObject(d);
            if (e != null) Marshal.ReleaseComObject(e);
        }
    }

    class App { public string Path, Name; public float Level; public bool Muted = true; }
    static readonly Dictionary<string, string> names = new Dictionary<string, string>();

    static string NameOf(string path)
    {
        if (path == "") return "Sonidos de Windows";
        lock (names)
        {
            string n;
            if (names.TryGetValue(path, out n)) return n;
            try { n = (FileVersionInfo.GetVersionInfo(path).FileDescription ?? "").Trim(); } catch (Exception) { n = ""; }
            return names[path] = n != "" ? n : System.IO.Path.GetFileNameWithoutExtension(path);
        }
    }

    // Un programa puede abrir varias sesiones: se muestran y se cambian juntas.
    public static List<object> Mixer()
    {
        var apps = new Dictionary<string, App>();
        EachSession((path, v) =>
        {
            string id = Program.Hash(path.ToLowerInvariant());
            App a; float x; bool m;
            if (!apps.TryGetValue(id, out a)) apps[id] = a = new App { Path = path, Name = NameOf(path) };
            v.Get(out x); v.GetMute(out m);
            a.Level = Math.Max(a.Level, x); a.Muted &= m;
        });
        var keys = new List<string>(apps.Keys);
        keys.Sort((a, b) => apps[a].Path == "" ? (apps[b].Path == "" ? 0 : 1) : apps[b].Path == "" ? -1 : string.Compare(apps[a].Name, apps[b].Name, StringComparison.CurrentCultureIgnoreCase));
        return keys.ConvertAll<object>(k => new Dictionary<string, object> {
            { "id", k }, { "nombre", apps[k].Name }, { "volumen", (int)Math.Round(apps[k].Level * 100) }, { "silencio", apps[k].Muted } });
    }

    public static string MixerPath(string id)
    {
        string res = "";
        EachSession((path, v) => { if (path != "" && Program.Hash(path.ToLowerInvariant()) == id) res = path; });
        return res;
    }

    // level -1: cambia el silencio.
    public static void SetApp(string id, int level)
    {
        bool found = false, all = true;
        var g = Guid.Empty;
        if (level < 0) EachSession((path, v) => { bool m; if (Program.Hash(path.ToLowerInvariant()) == id) { v.GetMute(out m); all &= m; } });
        EachSession((path, v) =>
        {
            if (Program.Hash(path.ToLowerInvariant()) != id) return;
            found = true;
            if (level < 0) v.SetMute(!all, ref g); else v.Set(Math.Min(100, level) / 100f, ref g);
        });
        if (!found) throw new DeckException("Ese programa ya no usa el audio");
    }
}

// Programa que está en primer plano, para mostrar su página.
static class Front
{
    delegate bool EnumProc(IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr w);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder s, ref int len);

    public static string PathOf(uint pid)
    {
        if (pid == 0) return "";
        IntPtr p = OpenProcess(0x1000, false, pid); // solo consulta; sirve también con juegos y programas de administrador
        if (p == IntPtr.Zero) return "";
        try
        {
            var s = new StringBuilder(1024); int n = s.Capacity;
            return QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : "";
        }
        finally { CloseHandle(p); }
    }

    public static string Exe()
    {
        uint pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        string p = PathOf(pid);
        return p == "" ? "" : Path.GetFileName(p);
    }

    // Programas con alguna ventana abierta, para el editor.
    public static List<string> Open()
    {
        var res = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        EnumWindows(delegate(IntPtr w, IntPtr l)
        {
            uint pid;
            if (!IsWindowVisible(w) || GetWindowTextLength(w) == 0) return true;
            GetWindowThreadProcessId(w, out pid);
            string p = PathOf(pid);
            // Las apps de la Tienda comparten este proceso: no se pueden distinguir por su nombre.
            if (p != "" && !p.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) res[Path.GetFileName(p)] = true;
            return true;
        }, IntPtr.Zero);
        return new List<string>(res.Keys);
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
                if (!Connected) { Connected = true; lastError = ""; Program.Log("OBS conectado."); }
            }
            catch (Exception e)
            {
                lock (gate) Drop();
                var de = e as DeckException;
                string msg = de != null ? de.Message : "";
                if (msg != "" && msg != lastError) Program.Log("OBS: " + msg);
                lastError = msg;
                Thread.Sleep(3000);
            }
            Thread.Sleep(700);
        }
    }

    void Drop()
    {
        if (Connected) Program.Log("OBS desconectado.");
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

// Lo que suena en el PC, según Windows (Spotify, navegadores y otros). Necesita Windows 10 1809 o posterior.
static class Media
{
    public class Track
    {
        public string Title = "", Artist = "", Cover = "";
        public bool Playing, Next, Prev;
        public double Position, Length, Rate = 1;
        public DateTime At;
    }
    public static volatile Track Now;
    static volatile string coverId = "", cover = "";

    public static void Loop()
    {
        while (true)
        {
            int wait = 1000;
            try { Reader.Read(); }
            catch (TypeLoadException) { return; } // este Windows no ofrece la función
            catch (FileNotFoundException) { return; }
            catch (Exception) { Now = null; Reader.Reset(); wait = 3000; }
            Thread.Sleep(wait);
        }
    }

    public static object State()
    {
        var t = Now;
        if (t == null) return null;
        // Los programas solo avisan de vez en cuando: el avance se calcula aquí.
        double pos = t.Position + (t.Playing ? Math.Max(0, (DateTime.UtcNow - t.At).TotalSeconds) * t.Rate : 0);
        return new Dictionary<string, object> { { "titulo", t.Title }, { "artista", t.Artist }, { "suena", t.Playing }, { "caratula", t.Cover },
            { "siguiente", t.Next }, { "anterior", t.Prev }, { "pos", (int)Math.Min(pos, t.Length) }, { "dur", (int)t.Length } };
    }

    public static object Cover() { return new Dictionary<string, object> { { "id", coverId }, { "img", cover } }; }

    public static void Do(string what)
    {
        if (Now == null) throw new DeckException("No hay nada sonando");
        bool ok;
        try { ok = Reader.Do(what); } catch (DeckException) { throw; } catch (Exception) { ok = false; }
        if (!ok) throw new DeckException("El programa no aceptó la orden");
    }

    // Aparte, para que MiDeck funcione aunque falten estos tipos de Windows.
    static class Reader
    {
        static WM.GlobalSystemMediaTransportControlsSessionManager manager;
        static string track = "";
        static int seen;

        static T Wait<T>(WFn.IAsyncOperation<T> o)
        {
            for (int i = 0; i < 300 && o.Status == WFn.AsyncStatus.Started; i++) Thread.Sleep(10);
            if (o.Status == WFn.AsyncStatus.Started) { o.Cancel(); throw new TimeoutException(); }
            return o.GetResults();
        }

        public static void Reset() { manager = null; track = ""; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Read()
        {
            if (manager == null) manager = Wait(WM.GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            var s = manager.GetCurrentSession();
            if (s == null) { Now = null; track = ""; return; }
            var p = Wait(s.TryGetMediaPropertiesAsync());
            var info = s.GetPlaybackInfo();
            var line = s.GetTimelineProperties();
            string title = (p.Title ?? "").Trim(), artist = (p.Artist ?? "").Trim();
            if (title == "" && artist == "") { Now = null; track = ""; return; }

            // La carátula puede llegar algo después que el título.
            string key = s.SourceAppUserModelId + "\n" + title + "\n" + artist;
            if (key != track) { track = key; seen = 0; coverId = cover = ""; }
            seen++;
            if (seen == 1 || seen == 3 || seen == 6 || seen == 12)
            {
                try { ReadCover(p.Thumbnail); } catch (Exception) { }
            }
            Now = new Track { Title = title, Artist = artist, Cover = coverId,
                Playing = info.PlaybackStatus == WM.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Next = info.Controls.IsNextEnabled, Prev = info.Controls.IsPreviousEnabled,
                Position = (line.Position - line.StartTime).TotalSeconds, Length = Math.Max(0, (line.EndTime - line.StartTime).TotalSeconds),
                Rate = info.PlaybackRate ?? 1, At = line.LastUpdatedTime.UtcDateTime };
        }

        static void ReadCover(WS.IRandomAccessStreamReference reference)
        {
            if (reference == null) return;
            byte[] raw;
            var open = reference.OpenReadAsync();
            for (int i = 0; i < 300 && open.Status == WFn.AsyncStatus.Started; i++) Thread.Sleep(10);
            using (var stream = open.GetResults())
            {
                if (stream.Size == 0 || stream.Size > 10000000) return;
                using (var reader = new WS.DataReader(stream.GetInputStreamAt(0)))
                {
                    raw = new byte[Wait(reader.LoadAsync((uint)stream.Size))];
                    reader.ReadBytes(raw);
                }
            }
            // Se reduce para que el teléfono la reciba rápido.
            using (var ms = new MemoryStream(raw))
            using (var img = Dr.Image.FromStream(ms))
            {
                double k = Math.Min(1, 480.0 / Math.Max(img.Width, img.Height));
                using (var small = new Dr.Bitmap(Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k)), Dr.Imaging.PixelFormat.Format24bppRgb))
                using (var g = Dr.Graphics.FromImage(small))
                using (var o = new MemoryStream())
                {
                    g.InterpolationMode = Dr.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(img, 0, 0, small.Width, small.Height);
                    small.Save(o, Dr.Imaging.ImageFormat.Jpeg);
                    string data = "data:image/jpeg;base64," + Convert.ToBase64String(o.ToArray());
                    cover = data; coverId = Program.Hash(data);
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool Do(string what)
        {
            var m = manager;
            var s = m == null ? null : m.GetCurrentSession();
            if (s == null) throw new DeckException("No hay nada sonando");
            return Wait(what == "siguiente" ? s.TrySkipNextAsync() : what == "anterior" ? s.TrySkipPreviousAsync() : s.TryTogglePlayPauseAsync());
        }
    }
}

// Icono real de un programa, como imagen PNG lista para la página.
static class Icons
{
    [StructLayout(LayoutKind.Sequential)] struct Size { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, Px, Py, Used, Important; }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo { public int Type, Width, Height, Stride; public short Planes, Bits; public IntPtr Data; }
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImageFactory { [PreserveSig] int GetImage(Size size, int flags, out IntPtr bitmap); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IImageFactory item);
    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out BitmapInfo info);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bmp, int start, int lines, byte[] bits, ref Header h, int usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr dc);

    static readonly Dictionary<string, string> cache = new Dictionary<string, string>();

    public static string Get(string value)
    {
        lock (cache)
        {
            string res;
            if (cache.TryGetValue(value, out res)) return res;
            res = "";
            var t = new Thread(delegate() { try { res = Load(value); } catch (Exception) { } });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            if (!t.Join(5000)) return "";
            if (cache.Count > 500) cache.Clear();
            cache[value] = res;
            return res;
        }
    }

    // Programa que abre un enlace propio, por ejemplo steam://open/main.
    static string Handler(string url)
    {
        using (var k = Registry.ClassesRoot.OpenSubKey(url.Substring(0, url.IndexOf(':')) + "\\shell\\open\\command"))
        {
            string c = (k == null ? null : k.GetValue(null) as string) ?? "";
            if (c.StartsWith("\"")) return c.Substring(1).Split('"')[0];
            int e = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return e < 0 ? "" : c.Substring(0, e + 4);
        }
    }

    static string Load(string value)
    {
        if (value == "" || value.StartsWith("\\\\") || value.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https:", StringComparison.OrdinalIgnoreCase)) return "";
        string path = value;
        if (value.Contains("://")) path = "shell:AppsFolder\\" + value; // juegos de Steam con acceso directo
        else if (!value.Contains(":") && !value.Contains("\\"))
        {
            path = Path.Combine(Environment.SystemDirectory, value);
            if (!File.Exists(path)) path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), value);
        }
        var iid = typeof(IImageFactory).GUID;
        IImageFactory f;
        if ((SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out f) != 0 || f == null)
            && (!value.Contains("://") || SHCreateItemFromParsingName(Handler(value), IntPtr.Zero, ref iid, out f) != 0 || f == null)) return "";
        IntPtr bmp;
        if (f.GetImage(new Size { X = 96, Y = 96 }, 4, out bmp) != 0) return "";
        try
        {
            BitmapInfo bi;
            GetObject(bmp, Marshal.SizeOf(typeof(BitmapInfo)), out bi);
            int w = bi.Width, h = Math.Abs(bi.Height);
            var hd = new Header { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
            var px = new byte[w * h * 4];
            var dc = GetDC(IntPtr.Zero);
            try { if (GetDIBits(dc, bmp, 0, h, px, ref hd, 0) == 0) return ""; } finally { ReleaseDC(IntPtr.Zero, dc); }
            bool alpha = false;
            for (int i = 3; i < px.Length && !alpha; i += 4) alpha = px[i] != 0;
            using (var img = new Dr.Bitmap(w, h, alpha ? Dr.Imaging.PixelFormat.Format32bppPArgb : Dr.Imaging.PixelFormat.Format32bppRgb))
            using (var ms = new MemoryStream())
            {
                var d = img.LockBits(new Dr.Rectangle(0, 0, w, h), Dr.Imaging.ImageLockMode.WriteOnly, img.PixelFormat);
                Marshal.Copy(px, 0, d.Scan0, px.Length);
                img.UnlockBits(d);
                img.Save(ms, Dr.Imaging.ImageFormat.Png);
                return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
            }
        }
        finally { DeleteObject(bmp); }
    }
}

// Ventana con la dirección y el PIN. Al cerrarla, MiDeck sigue junto al reloj.
class Window : WF.Form
{
    const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    static readonly string RunValue = "\"" + WF.Application.ExecutablePath + "\" --oculto";
    readonly WF.NotifyIcon tray = new WF.NotifyIcon();
    readonly WF.Label address = new WF.Label();
    readonly WF.CheckBox auto = new WF.CheckBox();
    readonly WF.ToolStripMenuItem autoItem = new WF.ToolStripMenuItem("Iniciar con Windows");
    readonly Func<string> getAddress;
    bool quitting, told, startHidden;

    public Window(Func<string> getAddress, string pin, string editor, bool hidden)
    {
        this.getAddress = getAddress;
        startHidden = hidden;
        Text = "MiDeck";
        Icon = Dr.Icon.ExtractAssociatedIcon(WF.Application.ExecutablePath);
        Font = new Dr.Font("Segoe UI", 10f);
        AutoScaleMode = WF.AutoScaleMode.Font;
        BackColor = Dr.Color.FromArgb(22, 24, 29);
        ForeColor = Dr.Color.FromArgb(242, 243, 245);
        FormBorderStyle = WF.FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = WF.FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = WF.AutoSizeMode.GrowAndShrink;

        var box = new WF.FlowLayoutPanel { FlowDirection = WF.FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new WF.Padding(24, 20, 24, 20) };
        Controls.Add(box);
        var soft = Dr.Color.FromArgb(169, 174, 184);
        box.Controls.Add(Text1("En el navegador del teléfono, abre:", soft));
        address.AutoSize = true; address.UseMnemonic = false;
        address.Font = new Dr.Font("Segoe UI Semibold", 15f);
        address.Margin = new WF.Padding(0, 2, 0, 14);
        box.Controls.Add(address);
        box.Controls.Add(Text1("Y escribe este PIN:", soft));
        box.Controls.Add(new WF.Label { Text = pin, AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 24f), Margin = new WF.Padding(0, 0, 0, 14) });

        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 0, 0, 14) };
        row.Controls.Add(Btn("Cambiar los botones", true, delegate { Program.Open(editor); }));
        row.Controls.Add(Btn("Copiar dirección", false, delegate { try { WF.Clipboard.SetText(getAddress().Split('\n')[0]); } catch (ExternalException) { } }));
        box.Controls.Add(row);

        auto.Text = "Iniciar con Windows"; auto.AutoSize = true; auto.Margin = new WF.Padding(0, 0, 0, 10);
        auto.Click += delegate { SetAuto(auto.Checked); };
        box.Controls.Add(auto);
        box.Controls.Add(Text1("Si cierras esta ventana, MiDeck sigue funcionando.\nPara salir, usa su icono junto al reloj.", soft));

        var menu = new WF.ContextMenuStrip();
        menu.Items.Add("Mostrar MiDeck", null, delegate { Reveal(); });
        menu.Items.Add("Cambiar los botones", null, delegate { Program.Open(editor); });
        autoItem.Click += delegate { SetAuto(!autoItem.Checked); };
        menu.Items.Add(autoItem);
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Salir", null, delegate { quitting = true; Close(); });
        menu.Opening += delegate { ReadAuto(); };
        tray.Icon = Icon; tray.Text = "MiDeck"; tray.ContextMenuStrip = menu; tray.Visible = true;
        tray.DoubleClick += delegate { Reveal(); };
        ReadAuto();
        address.Text = getAddress();
    }

    static WF.Label Text1(string t, Dr.Color c) { return new WF.Label { Text = t, AutoSize = true, ForeColor = c, Margin = new WF.Padding(0) }; }

    static WF.Button Btn(string t, bool main, EventHandler click)
    {
        var b = new WF.Button { Text = t, AutoSize = true, FlatStyle = WF.FlatStyle.Flat, Padding = new WF.Padding(8, 4, 8, 4), Margin = new WF.Padding(0, 0, 8, 0),
            BackColor = main ? Dr.Color.FromArgb(62, 207, 142) : Dr.Color.FromArgb(42, 46, 54), ForeColor = main ? Dr.Color.FromArgb(4, 21, 13) : Dr.Color.FromArgb(242, 243, 245) };
        b.FlatAppearance.BorderSize = 0;
        b.Click += click;
        return b;
    }

    void ReadAuto()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            auto.Checked = autoItem.Checked = k != null && (k.GetValue("MiDeck") as string) == RunValue;
    }

    void SetAuto(bool on)
    {
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue("MiDeck", RunValue); else k.DeleteValue("MiDeck", false);
        }
        catch (Exception) { WF.MessageBox.Show(this, "Windows no permitió cambiar el inicio automático.", "MiDeck"); }
        ReadAuto();
    }

    public void Reveal()
    {
        startHidden = false;
        address.Text = getAddress(); // la dirección puede haber cambiado
        ReadAuto();
        Show();
        WindowState = WF.FormWindowState.Normal;
        Activate();
    }

    // Arrancar oculto: se crea la ventana, para recibir avisos, pero no se muestra.
    protected override void SetVisibleCore(bool value)
    {
        if (startHidden) { if (!IsHandleCreated) CreateHandle(); value = false; }
        base.SetVisibleCore(value);
    }

    protected override void OnFormClosing(WF.FormClosingEventArgs e)
    {
        if (e.CloseReason == WF.CloseReason.UserClosing && !quitting)
        {
            e.Cancel = true;
            Hide();
            if (!told) { told = true; tray.ShowBalloonTip(4000, "MiDeck sigue funcionando", "Para salir, haz clic derecho en este icono.", WF.ToolTipIcon.None); }
            return;
        }
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(WF.FormClosedEventArgs e) { base.OnFormClosed(e); WF.Application.Exit(); }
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
            try { Read(res); } catch (Exception e) { Program.Log("No se pudo leer la lista de programas: " + e.Message); }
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
    static readonly System.Globalization.CultureInfo Spanish = new System.Globalization.CultureInfo("es-ES");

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

    public static string Hash(string s)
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
        if (r.Method == "GET" && r.Path == "/api/editor/ventanas") return Json.Write(Front.Open());
        if (r.Method == "POST" && r.Path == "/api/editor/icono")
            return Json.Write(new Dictionary<string, object> { { "png", Icons.Get(r.Body) } });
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

    // Minutos sin uso hasta el modo reposo; 0 lo desactiva.
    static int RestMinutes()
    {
        int n;
        return int.TryParse(Json.Str(Config, "reposo"), out n) && n >= 0 && n <= 240 ? n : 5;
    }

    // Página asociada al programa en primer plano, o -1.
    static int AutoPage()
    {
        string exe = null;
        var pages = Pages();
        for (int i = 0; i < pages.Count; i++)
        {
            object v;
            var list = pages[i].TryGetValue("programas", out v) && !(v is string) ? v as System.Collections.IEnumerable : null;
            if (list == null) continue;
            if (exe == null) exe = Front.Exe();
            foreach (var o in list) if (exe != "" && string.Equals(o as string, exe, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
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

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    public static void Log(string s) { try { Console.WriteLine(s); } catch (IOException) { } }
    public static void Open(string what)
    {
        try { using (Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })) { } } catch (Exception) { }
    }
    static int Fail(string s) { Log(s); WF.MessageBox.Show(s, "MiDeck", WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Warning); return 1; }

    // --oculto: sin ventana, solo el icono junto al reloj. --local: solo accesible desde este PC, para pruebas.
    [STAThread]
    static int Main(string[] args)
    {
        bool local = Array.IndexOf(args, "--local") >= 0, hidden = Array.IndexOf(args, "--oculto") >= 0;
        SetProcessDPIAware();
        WF.Application.EnableVisualStyles();
        WF.Application.SetCompatibleTextRenderingDefault(false);
        try { LoadConfig(); }
        catch (DeckException e) { return Fail(e.Message); }
        if (!int.TryParse(Json.Str(Config, "puerto"), out port) || port < 1 || port > 65535) port = 8765;

        // Si ya está abierto, solo muestra su ventana.
        bool first;
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, "MiDeck-mostrar-" + port, out first);
        if (!first) { show.Set(); return 0; }

        string pinFile = Path.Combine(Dir, "pin.txt");
        var listener = new TcpListener(local ? IPAddress.Loopback : IPAddress.Any, port);
        try
        {
            if (File.Exists(pinFile)) pin = File.ReadAllText(pinFile).Trim();
            if (string.IsNullOrEmpty(pin) || pin.Length < 6)
            {
                var b = new byte[4];
                using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
                pin = (BitConverter.ToUInt32(b, 0) % 1000000).ToString("D6");
                File.WriteAllText(pinFile, pin);
            }
            listener.Start();
        }
        catch (SocketException) { return Fail("Otro programa está usando el puerto " + port + ".\nSi es una versión anterior de MiDeck, ciérrala primero."); }
        catch (UnauthorizedAccessException) { return Fail("MiDeck no puede guardar en su carpeta.\nMuévela a Documentos, por ejemplo."); }

        new Thread(Obs.Loop) { IsBackground = true }.Start();
        new Thread(Sys.Loop) { IsBackground = true }.Start();
        new Thread(Media.Loop) { IsBackground = true }.Start();
        new Thread(delegate()
        {
            while (true)
            {
                var c = listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(delegate { Serve(c); });
            }
        }) { IsBackground = true }.Start();

        var window = new Window(delegate
        {
            var ips = local ? new List<string> { "127.0.0.1" } : LocalIps();
            if (ips.Count == 0) return "Sin conexión a la red";
            return string.Join("\n", ips.ConvertAll(ip => "http://" + ip + ":" + port));
        }, pin, "http://127.0.0.1:" + port + "/editor", hidden);
        new Thread(delegate()
        {
            while (true)
            {
                show.WaitOne();
                try { window.BeginInvoke((Action)window.Reveal); } catch (InvalidOperationException) { }
            }
        }) { IsBackground = true }.Start();
        WF.Application.Run(window);
        GC.KeepAlive(show);
        return 0;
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
        catch (Exception e) { Program.Log("Error: " + e.Message); }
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
            return Json.Write(new Dictionary<string, object> { { "paginas", pages }, { "version", version }, { "reposo", RestMinutes() } });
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
            return Json.Write(new Dictionary<string, object> { { "version", version }, { "obs", Obs.Connected }, { "activos", act }, { "pagina", AutoPage() },
                { "volumen", vol }, { "silencio", mute }, { "cpu", Sys.Cpu }, { "ram", Sys.Ram() },
                { "hora", DateTime.Now.ToString("HH:mm") }, { "fecha", DateTime.Now.ToString("dddd, d 'de' MMMM", Spanish) }, { "media", Media.State() } });
        }
        int n;
        if (method == "GET" && path == "/api/caratula") return Json.Write(Media.Cover());
        if (method == "POST" && (path == "/api/media/alternar" || path == "/api/media/siguiente" || path == "/api/media/anterior"))
        {
            Media.Do(path.Substring(11));
            return "{\"ok\":true}";
        }
        if (method == "GET" && path == "/api/mezcla") return Json.Write(Audio.Mixer());
        if (path.StartsWith("/api/mezcla/"))
        {
            var part = path.Substring(12).Split('/');
            if (part.Length == 2 && method == "GET" && part[1] == "icono")
                return Json.Write(new Dictionary<string, object> { { "png", Icons.Get(Audio.MixerPath(part[0])) } });
            if (part.Length == 2 && method == "POST" && (part[1] == "silencio" || (int.TryParse(part[1], out n) && n >= 0)))
            {
                Audio.SetApp(part[0], part[1] == "silencio" ? -1 : int.Parse(part[1]));
                return "{\"ok\":true}";
            }
        }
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
        if (method == "GET" && path.StartsWith("/api/icono/") && int.TryParse(path.Substring(11), out n))
        {
            var list = Buttons();
            bool ok = n >= 0 && n < list.Count && Json.Str(list[n], "tipo") == "abrir";
            return Json.Write(new Dictionary<string, object> { { "png", ok ? Icons.Get(Json.Str(list[n], "valor")) : "" } });
        }
        code = 404;
        throw new DeckException("No encontrado");
    }
}
