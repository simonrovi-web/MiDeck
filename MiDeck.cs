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

[assembly: System.Reflection.AssemblyVersion(Updates.Version + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(Updates.Version + ".0")]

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
// Recibe vídeo NDI y lo pasa a JPEG para el teléfono. Solo trabaja mientras alguien mira.
// Usa el componente NDI que ya esté en el PC: el oficial o el que incluye FL Studio.
static class Ndi
{
    const string Lib = "Processing.NDI.Lib.x64.dll";
    [StructLayout(LayoutKind.Sequential)] struct Source { public IntPtr Name, Url; }
    [StructLayout(LayoutKind.Sequential)] struct FindOptions { [MarshalAs(UnmanagedType.U1)] public bool Local; public IntPtr Groups, Ips; }
    [StructLayout(LayoutKind.Sequential)] struct RecvOptions { public Source From; public int Color, Bandwidth; [MarshalAs(UnmanagedType.U1)] public bool Fields; public IntPtr Name; }
    [StructLayout(LayoutKind.Sequential)] struct Video
    {
        public int W, H, FourCC, RateN, RateD; public float Aspect; public int Format;
        public long Timecode; public IntPtr Data; public int Stride; public IntPtr Meta; public long Stamp;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
    [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] static extern bool NDIlib_initialize();
    [DllImport(Lib)] static extern IntPtr NDIlib_find_create_v2(ref FindOptions o);
    [DllImport(Lib)] static extern IntPtr NDIlib_find_get_current_sources(IntPtr f, out uint n);
    [DllImport(Lib)] static extern IntPtr NDIlib_recv_create_v3(ref RecvOptions o);
    [DllImport(Lib)] static extern int NDIlib_recv_capture_v2(IntPtr r, ref Video v, IntPtr audio, IntPtr meta, uint ms);
    [DllImport(Lib)] static extern void NDIlib_recv_free_video_v2(IntPtr r, ref Video v);
    [DllImport(Lib)] static extern void NDIlib_recv_destroy(IntPtr r);

    static readonly object gate = new object();
    static readonly Dictionary<string, Receiver> open = new Dictionary<string, Receiver>();
    static bool loaded;
    static IntPtr finder;
    static int counter;

    static IEnumerable<string> Folders()
    {
        foreach (string v in new[] { "NDI_RUNTIME_DIR_V6", "NDI_RUNTIME_DIR_V5", "NDI_RUNTIME_DIR_V4" })
        {
            string d = Environment.GetEnvironmentVariable(v);
            if (!string.IsNullOrEmpty(d)) yield return d;
        }
        string fl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Image-Line");
        if (!Directory.Exists(fl)) yield break;
        foreach (string d in Directory.GetDirectories(fl, "FL Studio*"))
            yield return Path.Combine(d, "Plugins\\Fruity\\Effects\\ZGameEditor Visualizer");
    }

    static bool Ready()
    {
        if (loaded) return true;
        if (!Environment.Is64BitProcess) return false;
        foreach (string d in Folders())
        {
            string f = Path.Combine(d, Lib);
            // Una vez cargada por su ruta, las funciones de arriba usan esa misma copia.
            if (File.Exists(f) && LoadLibrary(f) != IntPtr.Zero) return loaded = NDIlib_initialize();
        }
        return false;
    }

    static string Utf8(IntPtr p)
    {
        if (p == IntPtr.Zero) return "";
        int n = 0;
        while (Marshal.ReadByte(p, n) != 0) n++;
        var b = new byte[n];
        Marshal.Copy(p, b, 0, n);
        return Encoding.UTF8.GetString(b);
    }

    // Hay que llamarla con "gate" tomado: los textos valen hasta la siguiente consulta.
    static List<Source> Sources()
    {
        var list = new List<Source>();
        if (finder == IntPtr.Zero)
        {
            var o = new FindOptions { Local = true };
            finder = NDIlib_find_create_v2(ref o);
            if (finder == IntPtr.Zero) return list;
            Thread.Sleep(1500); // las señales tardan un momento en anunciarse
        }
        uint n;
        IntPtr p = NDIlib_find_get_current_sources(finder, out n);
        int size = Marshal.SizeOf(typeof(Source));
        for (int i = 0; i < n; i++) list.Add((Source)Marshal.PtrToStructure(IntPtr.Add(p, i * size), typeof(Source)));
        return list;
    }

    public static Dictionary<string, object> State()
    {
        lock (gate)
        {
            var names = new List<string>();
            bool ok = Ready();
            if (ok) foreach (var s in Sources()) names.Add(Utf8(s.Name));
            // Primero las de este PC, que NDI nombra como "EQUIPO (señal)".
            string own = Environment.MachineName + " (";
            names.Sort((a, b) =>
            {
                bool x = a.StartsWith(own, StringComparison.OrdinalIgnoreCase), y = b.StartsWith(own, StringComparison.OrdinalIgnoreCase);
                return x != y ? (x ? -1 : 1) : StringComparer.CurrentCultureIgnoreCase.Compare(a, b);
            });
            return new Dictionary<string, object> { { "disponible", ok }, { "fuentes", names } };
        }
    }

    // Espera un cuadro JPEG distinto del número "n" y lo actualiza; sin señal, devuelve null.
    public static byte[] Frame(string name, ref int n)
    {
        Receiver r;
        lock (gate)
        {
            if (!Ready()) throw new DeckException("No hay ningún componente NDI en el PC");
            if (string.IsNullOrEmpty(name) || name.Length > 250) throw new DeckException("Falta la señal NDI");
            if (!open.TryGetValue(name, out r))
            {
                if (open.Count >= 4) throw new DeckException("Ya hay cuatro señales NDI abiertas");
                open[name] = r = new Receiver(name);
                new Thread(r.Loop) { IsBackground = true }.Start();
            }
            r.Asked = DateTime.UtcNow;
        }
        return r.Wait(ref n);
    }

    class Receiver
    {
        const int MaxWidth = 960;
        readonly string name;
        public DateTime Asked;
        byte[] image;
        int number;
        static readonly Dr.Imaging.ImageCodecInfo Jpeg = Array.Find(Dr.Imaging.ImageCodecInfo.GetImageEncoders(), c => c.MimeType == "image/jpeg");

        public Receiver(string name) { this.name = name; }

        public byte[] Wait(ref int n)
        {
            lock (this)
            {
                var end = DateTime.UtcNow.AddMilliseconds(1500);
                while (image == null || number == n)
                {
                    int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) return null;
                    Monitor.Wait(this, left);
                }
                n = number;
                return image;
            }
        }

        public void Loop()
        {
            IntPtr text = IntPtr.Zero, r = IntPtr.Zero;
            try
            {
                var b = Encoding.UTF8.GetBytes(name + "\0");
                text = Marshal.AllocHGlobal(b.Length);
                Marshal.Copy(b, 0, text, b.Length);
                // Color 0: BGRX/BGRA. Ancho de banda 0: la versión reducida que NDI ofrece para vistas previas.
                var o = new RecvOptions { From = new Source { Name = text }, Color = 0, Bandwidth = 0, Fields = false };
                lock (gate)
                {
                    // Con la dirección ya conocida conecta antes; sin ella, NDI la busca por el nombre.
                    foreach (var s in Sources()) if (Utf8(s.Name) == name) o.From.Url = s.Url;
                    r = NDIlib_recv_create_v3(ref o);
                }
                var last = DateTime.MinValue;
                while (true)
                {
                    lock (gate)
                        if (r == IntPtr.Zero || DateTime.UtcNow - Asked > TimeSpan.FromSeconds(5)) { open.Remove(name); return; }
                    var v = new Video();
                    if (NDIlib_recv_capture_v2(r, ref v, IntPtr.Zero, IntPtr.Zero, 500) != 1) continue;
                    try
                    {
                        // Deja pasar todas las de una señal a 30 por segundo y la mitad de una a 60.
                        if ((DateTime.UtcNow - last).TotalMilliseconds < 25 || v.Data == IntPtr.Zero) continue;
                        last = DateTime.UtcNow;
                        var img = Encode(v);
                        lock (this) { image = img; number = Interlocked.Increment(ref counter); Monitor.PulseAll(this); }
                    }
                    finally { NDIlib_recv_free_video_v2(r, ref v); }
                }
            }
            catch (Exception e)
            {
                Program.Log("NDI: " + e.Message);
                lock (gate) open.Remove(name);
            }
            finally
            {
                if (r != IntPtr.Zero) NDIlib_recv_destroy(r);
                if (text != IntPtr.Zero) Marshal.FreeHGlobal(text);
            }
        }

        static byte[] Encode(Video v)
        {
            using (var ms = new MemoryStream())
            using (var ps = new Dr.Imaging.EncoderParameters(1))
            using (var full = new Dr.Bitmap(v.W, v.H, v.Stride, Dr.Imaging.PixelFormat.Format32bppRgb, v.Data))
            {
                ps.Param[0] = new Dr.Imaging.EncoderParameter(Dr.Imaging.Encoder.Quality, 70L);
                if (v.W <= MaxWidth) full.Save(ms, Jpeg, ps);
                else using (var small = new Dr.Bitmap(full, MaxWidth, Math.Max(1, v.H * MaxWidth / v.W))) small.Save(ms, Jpeg, ps);
                return ms.ToArray();
            }
        }
    }
}

// Pantalla del PC para verla y tocarla desde el teléfono. Solo captura mientras alguien la mira.
static class Screens
{
    static readonly Dictionary<int, Shot> open = new Dictionary<int, Shot>();
    static int counter;

    public static WF.Screen[] All()
    {
        var a = WF.Screen.AllScreens;
        Array.Sort(a, (x, y) => x.Primary != y.Primary ? (x.Primary ? -1 : 1) : x.Bounds.X.CompareTo(y.Bounds.X));
        return a;
    }

    public static byte[] Frame(int screen, ref int n)
    {
        Shot s;
        lock (open)
        {
            if (!open.TryGetValue(screen, out s))
            {
                open[screen] = s = new Shot { Screen = screen };
                new Thread(s.Loop) { IsBackground = true }.Start();
            }
            s.Asked = DateTime.UtcNow;
        }
        lock (s)
        {
            // Si nada cambia, repite la última imagen cada segundo y medio para mantener la conexión.
            if (s.Image == null || s.Number == n) Monitor.Wait(s, 1500);
            n = s.Number;
            return s.Image;
        }
    }

    class Shot
    {
        public int Screen, Number;
        public DateTime Asked;
        public byte[] Image;

        public void Loop()
        {
            byte[] before = null;
            Dr.Bitmap full = null, small = null;
            try
            {
                while (true)
                {
                    lock (open) if (DateTime.UtcNow - Asked > TimeSpan.FromSeconds(5)) { open.Remove(Screen); return; }
                    var start = DateTime.UtcNow;
                    byte[] img = null;
                    bool same = false;
                    try
                    {
                        var all = All();
                        var b = all[Math.Min(Screen, all.Length) - 1].Bounds;
                        if (full == null || full.Width != b.Width || full.Height != b.Height)
                        {
                            if (full != null) { full.Dispose(); small.Dispose(); }
                            int w = Math.Min(1280, b.Width);
                            full = new Dr.Bitmap(b.Width, b.Height, Dr.Imaging.PixelFormat.Format32bppRgb);
                            small = new Dr.Bitmap(w, Math.Max(1, b.Height * w / b.Width), Dr.Imaging.PixelFormat.Format32bppRgb);
                        }
                        using (var g = Dr.Graphics.FromImage(full)) g.CopyFromScreen(b.Location, Dr.Point.Empty, b.Size);
                        using (var g = Dr.Graphics.FromImage(small))
                        {
                            g.InterpolationMode = Dr.Drawing2D.InterpolationMode.Bilinear;
                            g.CompositingMode = Dr.Drawing2D.CompositingMode.SourceCopy;
                            g.DrawImage(full, 0, 0, small.Width, small.Height);
                            g.CompositingMode = Dr.Drawing2D.CompositingMode.SourceOver;
                            // La captura no incluye el puntero: se dibuja encima.
                            var p = WF.Cursor.Position;
                            if (b.Contains(p))
                            {
                                float x = (p.X - b.X) * (float)small.Width / b.Width, y = (p.Y - b.Y) * (float)small.Height / b.Height;
                                var arrow = new[] { new Dr.PointF(x, y), new Dr.PointF(x, y + 20), new Dr.PointF(x + 5, y + 15), new Dr.PointF(x + 14, y + 14) };
                                g.FillPolygon(Dr.Brushes.White, arrow);
                                g.DrawPolygon(Dr.Pens.Black, arrow);
                            }
                        }
                        var raw = Bytes(small);
                        same = before != null && Same(raw, before);
                        before = raw;
                        if (!same) img = Jpeg(small);
                    }
                    catch (Exception) { before = null; } // con el PC bloqueado Windows no deja capturar
                    if (!same) lock (this) { Image = img; Number = Interlocked.Increment(ref counter); Monitor.PulseAll(this); }
                    int left = (img == null && !same ? 500 : 50) - (int)(DateTime.UtcNow - start).TotalMilliseconds;
                    if (left > 0) Thread.Sleep(left);
                }
            }
            finally { if (full != null) { full.Dispose(); small.Dispose(); } }
        }

        static byte[] Bytes(Dr.Bitmap b)
        {
            var d = b.LockBits(new Dr.Rectangle(0, 0, b.Width, b.Height), Dr.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
            try { var r = new byte[d.Stride * d.Height]; Marshal.Copy(d.Scan0, r, 0, r.Length); return r; }
            finally { b.UnlockBits(d); }
        }

        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)] static extern int memcmp(byte[] a, byte[] b, UIntPtr n);
        static bool Same(byte[] a, byte[] b) { return a.Length == b.Length && memcmp(a, b, (UIntPtr)a.Length) == 0; }

        static readonly Dr.Imaging.ImageCodecInfo Codec = Array.Find(Dr.Imaging.ImageCodecInfo.GetImageEncoders(), c => c.MimeType == "image/jpeg");
        static byte[] Jpeg(Dr.Bitmap b)
        {
            using (var ms = new MemoryStream())
            using (var ps = new Dr.Imaging.EncoderParameters(1))
            {
                ps.Param[0] = new Dr.Imaging.EncoderParameter(Dr.Imaging.Encoder.Quality, 60L);
                b.Save(ms, Codec, ps);
                return ms.ToArray();
            }
        }
    }
}

// Salida MIDI, para manejar FL Studio y otros programas a través de un puerto virtual como loopMIDI.
class MidiPort : IDisposable
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Caps { public ushort Mid, Pid; public uint Ver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public ushort Tech, Voices, Notes, Mask; public uint Support; }
    [DllImport("winmm.dll")] static extern int midiOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int midiOutGetDevCapsW(UIntPtr id, out Caps c, int size);
    [DllImport("winmm.dll")] static extern int midiOutOpen(out IntPtr h, int id, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int midiOutShortMsg(IntPtr h, int msg);
    [DllImport("winmm.dll")] static extern int midiOutClose(IntPtr h);

    IntPtr handle;
    readonly HashSet<int> held = new HashSet<int>();

    public static List<string> Names()
    {
        var res = new List<string>();
        for (int i = 0, n = midiOutGetNumDevs(); i < n; i++)
        {
            Caps c;
            res.Add(midiOutGetDevCapsW((UIntPtr)(uint)i, out c, Marshal.SizeOf(typeof(Caps))) == 0 ? c.Name : "");
        }
        return res;
    }

    // Sin nombre, usa el primer puerto que no sea el sintetizador de Windows.
    public MidiPort(string name)
    {
        var all = Names();
        int id = name == "" ? all.FindIndex(x => x != "" && !x.StartsWith("Microsoft GS")) : all.IndexOf(name);
        if (id < 0) throw new DeckException(name == "" ? "No hay ningún puerto MIDI. Instala loopMIDI en el PC y crea un puerto." : "No encuentro el puerto MIDI «" + name + "»");
        if (midiOutOpen(out handle, id, IntPtr.Zero, IntPtr.Zero, 0) != 0) throw new DeckException("El puerto MIDI «" + all[id] + "» está ocupado");
    }

    public void Control(int cc, int v) { midiOutShortMsg(handle, 0xB0 | cc << 8 | v << 16); }
    public void Note(int n, int v)
    {
        if (v > 0) held.Add(n); else held.Remove(n);
        midiOutShortMsg(handle, (v > 0 ? 0x90 : 0x80) | n << 8 | v << 16);
    }
    public void Dispose()
    {
        foreach (int n in new List<int>(held)) Note(n, 0); // si se corta, no deja notas sonando
        midiOutClose(handle);
    }
}

// Avisa cuando hay una versión nueva en GitHub y la instala si el usuario lo pide.
static class Updates
{
    public const string Version = "2.0.0";
#if PRUEBA
    const string Feed = "http://127.0.0.1:8797/latest", Files = "http://127.0.0.1:8797/";
#else
    const string Feed = "https://api.github.com/repos/simonrovi-web/MiDeck/releases/latest", Files = "https://github.com/simonrovi-web/MiDeck/releases/download/";
#endif
    public const string Page = "https://github.com/simonrovi-web/MiDeck/releases/latest";
    static string url, sum;
    public static string Found = "";

    static WebClient Client()
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        var c = new WebClient { Encoding = Encoding.UTF8 };
        c.Headers["User-Agent"] = "MiDeck";
        return c;
    }

    // Una consulta al abrir y otra cada día. "avisarVersiones": false en config.json las desactiva.
    public static void Loop()
    {
        string told = "";
#if !PRUEBA
        Thread.Sleep(30000);
#endif
        while (true)
        {
            try
            {
                if (Json.Str(Program.Config, "avisarVersiones") != "False" && Check() && Found != told)
                {
                    told = Found;
                    Window.Notify("MiDeck " + Found + " disponible", "Abre MiDeck y pulsa Instalar.");
                }
            }
            catch (Exception e) { Program.Log("Versiones: " + e.Message); }
            Thread.Sleep(TimeSpan.FromHours(24));
        }
    }

    public static bool Check()
    {
        Dictionary<string, object> d;
        using (var c = Client()) d = Json.Parse(c.DownloadString(Feed));
        Version there;
        string tag = Json.Str(d, "tag_name").TrimStart('v');
        if (!System.Version.TryParse(tag, out there) || there <= new Version(Version)) { Found = ""; Window.Refresh2(); return false; }
        url = sum = null;
        object list;
        if (d.TryGetValue("assets", out list) && list is System.Collections.IEnumerable)
            foreach (var o in (System.Collections.IEnumerable)list)
            {
                var a = o as Dictionary<string, object>;
                string u = Json.Str(a, "browser_download_url"), h = Json.Str(a, "digest");
                if (Json.Str(a, "name") == "Instalar-MiDeck.exe" && u.StartsWith(Files) && h.StartsWith("sha256:")) { url = u; sum = h.Substring(7); }
            }
        Found = tag;
        Window.Refresh2();
        return true;
    }

    // Descarga el instalador, comprueba que es el publicado y lo abre.
    public static void Install()
    {
        if (url == null) { Program.Open(Page); return; }
        byte[] data;
        using (var c = Client()) data = c.DownloadData(url);
        string got;
        using (var h = SHA256.Create()) got = BitConverter.ToString(h.ComputeHash(data)).Replace("-", "");
        if (!got.Equals(sum, StringComparison.OrdinalIgnoreCase)) throw new DeckException("La descarga no coincide con la publicada. No se ha instalado nada.");
        string dir = Path.Combine(Path.GetTempPath(), "MiDeck-" + Guid.NewGuid().ToString("N").Substring(0, 8)), file = Path.Combine(dir, "Instalar-MiDeck.exe");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(file, data);
        using (Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })) { }
    }
}

// Botones temporizador. La cuenta la lleva el PC: sigue aunque el teléfono se apague.
static class Timers
{
    class Item { public DateTime End; public bool Told; }
    static readonly Dictionary<string, Item> items = new Dictionary<string, Item>();
    static Timer clock;

    // "5" son minutos; "1:30", minutos y segundos.
    public static int Parse(string s)
    {
        var p = (s ?? "").Trim().Split(':');
        int m, sec = 0;
        if (p.Length > 2 || !int.TryParse(p[0], out m) || (p.Length == 2 && (!int.TryParse(p[1], out sec) || sec > 59)) || m < 0 || sec < 0 || m > 1440 || m * 60 + sec < 1)
            throw new DeckException("el tiempo debe ser como 5 o 1:30");
        return m * 60 + sec;
    }

    static string Key(string name, string value) { return name + "\n" + value; }

    // Un toque lo inicia; otro lo cancela, o quita el aviso si ya terminó.
    public static void Toggle(string name, string value)
    {
        int s = Parse(value);
        lock (items)
        {
            if (!items.Remove(Key(name, value))) items[Key(name, value)] = new Item { End = DateTime.UtcNow.AddSeconds(s) };
            if (clock == null) clock = new Timer(delegate { Tick(); }, null, 250, 250);
        }
    }

    // Segundos que quedan, 0 si acaba de terminar o -1 si está parado.
    public static int Left(string name, string value)
    {
        Item i;
        lock (items) return items.TryGetValue(Key(name, value), out i) ? Math.Max(0, (int)Math.Ceiling((i.End - DateTime.UtcNow).TotalSeconds)) : -1;
    }

    static void Tick()
    {
        var done = new List<string>();
        lock (items)
        {
            var old = new List<string>();
            foreach (var p in items)
            {
                if (p.Value.End > DateTime.UtcNow) continue;
                if (!p.Value.Told) { p.Value.Told = true; done.Add(p.Key.Split('\n')[0]); }
                if (DateTime.UtcNow - p.Value.End > TimeSpan.FromSeconds(15)) old.Add(p.Key);
            }
            foreach (string k in old) items.Remove(k);
            if (items.Count == 0 && clock != null) { clock.Dispose(); clock = null; }
        }
        foreach (string n in done) Window.Notify(n == "" ? "Temporizador" : n, "Se acabó el tiempo.");
    }
}

class Window : WF.Form
{
    const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    static readonly string RunValue = "\"" + WF.Application.ExecutablePath + "\" --oculto";
    readonly WF.NotifyIcon tray = new WF.NotifyIcon();
    readonly WF.Label address = new WF.Label();
    readonly WF.CheckBox auto = new WF.CheckBox();
    readonly WF.ToolStripMenuItem autoItem = new WF.ToolStripMenuItem("Iniciar con Windows");
    readonly WF.PictureBox code = new WF.PictureBox();
    readonly Func<string> getAddress;
    readonly string pin;
    readonly WF.FlowLayoutPanel news = new WF.FlowLayoutPanel();
    readonly WF.Label newsText = new WF.Label();
    WF.Button newsGo;
    bool quitting, told, startHidden;

    public Window(Func<string> getAddress, string pin, string editor, bool hidden)
    {
        this.getAddress = getAddress;
        this.pin = pin;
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
        news.AutoSize = true; news.WrapContents = false; news.Visible = false; news.Margin = new WF.Padding(0, 0, 0, 14);
        newsText.AutoSize = true; newsText.Margin = new WF.Padding(0, 9, 12, 0);
        newsGo = Btn("Instalar", true, delegate { InstallNew(); });
        news.Controls.Add(newsText); news.Controls.Add(newsGo);
        box.Controls.Add(news);
        var top = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 0, 0, 14) };
        var how = new WF.FlowLayoutPanel { FlowDirection = WF.FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new WF.Padding(16, 0, 0, 0) };
        code.SizeMode = WF.PictureBoxSizeMode.AutoSize; code.Margin = new WF.Padding(0); code.AccessibleName = "Código QR para conectar el teléfono";
        top.Controls.Add(code);
        top.Controls.Add(how);
        box.Controls.Add(top);
        how.Controls.Add(Text1("Escanea el código con el teléfono\no abre en su navegador:", soft));
        address.AutoSize = true; address.UseMnemonic = false;
        address.Font = new Dr.Font("Segoe UI Semibold", 15f);
        address.Margin = new WF.Padding(0, 2, 0, 14);
        how.Controls.Add(address);
        how.Controls.Add(Text1("Y escribe este PIN:", soft));
        how.Controls.Add(new WF.Label { Text = pin, AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 24f), Margin = new WF.Padding(0) });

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
        menu.Items.Add("Buscar versión nueva", null, delegate { LookNew(); });
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Salir", null, delegate { quitting = true; Close(); });
        menu.Opening += delegate { ReadAuto(); };
        tray.Icon = Icon; tray.Text = "MiDeck"; tray.ContextMenuStrip = menu; tray.Visible = true;
        tray.DoubleClick += delegate { Reveal(); };
        tray.BalloonTipClicked += delegate { if (Updates.Found != "") Reveal(); };
        ReadAuto();
        ShowAddress();
        current = this;
    }

    // Muestra u oculta la línea de versión nueva.
    public static void Refresh2()
    {
        var w = current;
        if (w == null) return;
        try
        {
            w.BeginInvoke((Action)delegate
            {
                w.newsText.Text = "MiDeck " + Updates.Found + " disponible. Tienes la " + Updates.Version + ".";
                w.newsGo.Text = "Instalar"; w.newsGo.Enabled = true;
                w.news.Visible = Updates.Found != "";
            });
        }
        catch (InvalidOperationException) { }
    }

    void InstallNew()
    {
        newsGo.Enabled = false; newsGo.Text = "Descargando…";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { Updates.Install(); }
            catch (DeckException e) { error = e.Message; }
            catch (Exception) { error = "No se pudo descargar. Comprueba tu conexión e inténtalo otra vez."; }
            Refresh2();
            if (error != null) try { BeginInvoke((Action)delegate { WF.MessageBox.Show(this, error, "MiDeck", WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Warning); }); } catch (InvalidOperationException) { }
        });
    }

    void LookNew()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (Updates.Check()) BeginInvoke((Action)Reveal);
                else Notify("MiDeck " + Updates.Version, "Ya tienes la última versión.");
            }
            catch (Exception) { Notify("MiDeck", "No se pudo consultar si hay una versión nueva."); }
        });
    }

    // El PIN va detrás de #, que el navegador no envía por la red; la página lo borra de la barra al leerlo.
    void ShowAddress()
    {
        string a = getAddress();
        if (a == address.Text) return;
        address.Text = a;
        var old = code.Image;
        bool ok = a.StartsWith("http"); // code.Visible da false hasta que se muestra la ventana
        code.Image = ok ? Qr.Draw(a.Split('\n')[0] + "/#" + pin, Math.Max(4, Font.Height / 4)) : null;
        code.Visible = ok;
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

    static Window current;
    public static void Notify(string title, string text)
    {
        var w = current;
        if (w == null) return;
        try { w.BeginInvoke((Action)delegate { System.Media.SystemSounds.Exclamation.Play(); w.tray.ShowBalloonTip(8000, title, text, WF.ToolTipIcon.None); }); }
        catch (InvalidOperationException) { }
    }

    public void Reveal()
    {
        startHidden = false;
        ShowAddress(); // la dirección puede haber cambiado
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

// Código QR de versión 3 con corrección M: 29x29 módulos y hasta 42 bytes, de sobra para la dirección y el PIN.
static class Qr
{
    const int N = 29, DataLen = 44, EccLen = 26;

    static int Mul(int a, int b)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((b >> i) & 1) * a; }
        return z;
    }

    static byte[] Codewords(string text)
    {
        var s = Encoding.UTF8.GetBytes(text);
        if (s.Length > DataLen - 2) throw new ArgumentException("texto demasiado largo");
        var all = new byte[DataLen + EccLen];
        // Modo byte (0100), longitud de 8 bits, datos y cierre 0000: todo queda desplazado medio byte.
        all[0] = (byte)(0x40 | s.Length >> 4);
        all[1] = (byte)(s.Length << 4);
        for (int i = 0; i < s.Length; i++) { all[i + 1] |= (byte)(s[i] >> 4); all[i + 2] = (byte)(s[i] << 4); }
        for (int i = s.Length + 2, k = 0; i < DataLen; i++, k++) all[i] = (byte)(k % 2 == 0 ? 0xEC : 0x11);

        var div = new int[EccLen]; div[EccLen - 1] = 1;
        for (int i = 0, root = 1; i < EccLen; i++, root = Mul(root, 2))
            for (int j = 0; j < EccLen; j++) { div[j] = Mul(div[j], root); if (j + 1 < EccLen) div[j] ^= div[j + 1]; }
        var rem = new int[EccLen];
        for (int i = 0; i < DataLen; i++)
        {
            int f = all[i] ^ rem[0];
            for (int j = 0; j < EccLen; j++) rem[j] = (j + 1 < EccLen ? rem[j + 1] : 0) ^ Mul(div[j], f);
        }
        for (int i = 0; i < EccLen; i++) all[DataLen + i] = (byte)rem[i];
        return all;
    }

    static bool Mask(int m, int x, int y)
    {
        switch (m)
        {
            case 0: return (x + y) % 2 == 0;
            case 1: return y % 2 == 0;
            case 2: return x % 3 == 0;
            case 3: return (x + y) % 3 == 0;
            case 4: return (x / 3 + y / 2) % 2 == 0;
            case 5: return x * y % 2 + x * y % 3 == 0;
            case 6: return (x * y % 2 + x * y % 3) % 2 == 0;
            default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
        }
    }

    // [columna, fila]; true es oscuro.
    public static bool[,] Encode(string text)
    {
        var data = Codewords(text);
        bool[,] best = null;
        int low = int.MaxValue;
        for (int m = 0; m < 8; m++)
        {
            bool[,] g = new bool[N, N], fix = new bool[N, N];
            Action<int, int, bool> set = delegate(int x, int y, bool on) { g[x, y] = on; fix[x, y] = true; };
            for (int i = 0; i < N; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
            foreach (var c in new[] { new[] { 3, 3 }, new[] { N - 4, 3 }, new[] { 3, N - 4 } })
                for (int dy = -4; dy <= 4; dy++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int d = Math.Max(Math.Abs(dx), Math.Abs(dy)), x = c[0] + dx, y = c[1] + dy;
                        if (x >= 0 && x < N && y >= 0 && y < N) set(x, y, d != 2 && d != 4);
                    }
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++) set(22 + dx, 22 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);

            int bch = m; // corrección M = 00
            for (int i = 0; i < 10; i++) bch = (bch << 1) ^ ((bch >> 9) * 0x537);
            int f = (m << 10 | bch) ^ 0x5412;
            for (int i = 0; i < 15; i++)
            {
                bool on = (f >> i & 1) == 1;
                if (i < 8) { set(8, i < 6 ? i : i + 1, on); set(N - 1 - i, 8, on); }
                else { set(i == 8 ? 7 : 14 - i, 8, on); set(8, N - 15 + i, on); }
            }
            set(8, N - 8, true);

            int n = 0;
            for (int right = N - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int v = 0; v < N; v++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j, y = ((right + 1) & 2) == 0 ? N - 1 - v : v;
                        if (fix[x, y]) continue;
                        bool on = n < data.Length * 8 && (data[n / 8] >> (7 - n % 8) & 1) == 1;
                        g[x, y] = on ^ Mask(m, x, y);
                        n++;
                    }
            }

            // Se elige la máscara con menos zonas lisas, que son las que confunden a la cámara.
            int bad = 0;
            for (int a = 0; a < N; a++)
                for (int b = 0, rx = 0, ry = 0; b < N; b++)
                {
                    rx = b > 0 && g[b, a] == g[b - 1, a] ? rx + 1 : 1;
                    ry = b > 0 && g[a, b] == g[a, b - 1] ? ry + 1 : 1;
                    bad += (rx == 5 ? 3 : rx > 5 ? 1 : 0) + (ry == 5 ? 3 : ry > 5 ? 1 : 0);
                    if (a > 0 && b > 0 && g[a, b] == g[a - 1, b] && g[a, b] == g[a, b - 1] && g[a, b] == g[a - 1, b - 1]) bad += 3;
                }
            if (bad < low) { low = bad; best = g; }
        }
        return best;
    }

    public static Dr.Bitmap Draw(string text, int scale)
    {
        const int quiet = 4;
        var g = Encode(text);
        int size = (N + quiet * 2) * scale;
        var b = new Dr.Bitmap(size, size);
        using (var d = Dr.Graphics.FromImage(b))
        {
            d.Clear(Dr.Color.White);
            for (int x = 0; x < N; x++)
                for (int y = 0; y < N; y++)
                    if (g[x, y]) d.FillRectangle(Dr.Brushes.Black, (x + quiet) * scale, (y + quiet) * scale, scale, scale);
        }
        return b;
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
        if (t == "microfono" || t == "bloquear" || t == "visor" || t == "raton" || t == "pantalla" || t == "midi") return;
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
                if (kind == "visor" || kind == "raton" || kind == "pantalla" || kind == "midi" || kind == "tiempo") throw new DeckException("una macro no puede usar funciones que se abren en el teléfono ni temporizadores");
                if (kind != "esperar") { CheckAction(kind, arg); continue; }
                if (!int.TryParse(arg, out ms) || ms < 0 || (wait += ms) > 6000) throw new DeckException("las esperas deben sumar como mucho 6000 ms");
            }
            if (n == 0) throw new DeckException("la macro no tiene pasos");
            return;
        }
        if (t == "tiempo") { Timers.Parse(v); return; }
        if (t != "teclas" && t != "texto" && t != "abrir" && t != "obs") throw new DeckException("acción desconocida");
        if (v.Trim() == "") throw new DeckException(t == "teclas" ? "falta el atajo" : t == "texto" ? "falta el texto" : t == "abrir" ? "falta el programa o la web" : "falta la acción de OBS");
        if (t == "teclas") Keys.Parse(v);
        if (t == "obs" && v != "stream" && v != "grabar" && !(v.StartsWith("escena:") && v.Length > 7) && !(v.StartsWith("silenciar:") && v.Length > 10))
            throw new DeckException("falta el nombre de la escena o fuente de OBS");
    }

    // Segunda función de un botón, al mantenerlo pulsado, o null.
    static Dictionary<string, object> Hold(Dictionary<string, object> b)
    {
        object v;
        return b.TryGetValue("largo", out v) ? v as Dictionary<string, object> : null;
    }

    static void Validate(Dictionary<string, object> c)
    {
        var pages = c == null ? new List<Dictionary<string, object>>() : Items(c, "paginas");
        if (pages.Count == 0) throw new DeckException("Debe haber al menos una página");
        foreach (var p in pages)
            foreach (var b in Items(p, "botones"))
            {
                object v; b.TryGetValue("valor", out v);
                bool second = false;
                try
                {
                    CheckAction(Json.Str(b, "tipo"), v);
                    var hold = Hold(b);
                    if (hold == null) continue;
                    second = true;
                    hold.TryGetValue("valor", out v);
                    CheckAction(Json.Str(hold, "tipo"), v);
                }
                catch (DeckException e) { throw new DeckException("«" + Json.Str(b, "texto") + "» en " + Json.Str(p, "nombre") + (second ? ", al mantener pulsado: " : ": ") + e.Message); }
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
        if (r.Method == "GET" && r.Path == "/api/editor/midi") return Json.Write(MidiPort.Names());
        if (r.Method == "GET" && r.Path == "/api/editor/apps") return Json.Write(Apps.List());
        if (r.Method == "GET" && r.Path == "/api/editor/ventanas") return Json.Write(Front.Open());
        if (r.Method == "POST" && r.Path == "/api/editor/icono")
            return Json.Write(new Dictionary<string, object> { { "png", Icons.Get(r.Body) } });
        if (r.Method == "GET" && r.Path == "/api/editor/ndi") return Json.Write(Ndi.State());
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

    // Señal NDI del modo reposo: null si se muestra el reloj, "" para usar la primera que haya.
    static string RestSignal()
    {
        object v;
        return Config.TryGetValue("reposoVisor", out v) ? v as string : null;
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
        else if (t == "tiempo") throw new DeckException("El temporizador se inicia desde el teléfono");
        else if (t == "raton" || t == "pantalla" || t == "midi") throw new DeckException("Esta función se abre desde el teléfono");
        else if (t == "visor") throw new DeckException("El visor se abre desde el teléfono");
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
#if !PRUEBA
        if (!local)
#endif
        new Thread(Updates.Loop) { IsBackground = true }.Start();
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
                string key = "", origin = "";
                for (int i = 0; i < 100; i++)
                {
                    string h = ReadLine(s);
                    if (h == "") break;
                    int k = h.IndexOf(':');
                    if (k < 0) continue;
                    string name = h.Substring(0, k).Trim().ToLowerInvariant(), val = h.Substring(k + 1).Trim();
                    if (name == "x-pin") r.Pin = val;
                    if (name == "sec-websocket-key") key = val;
                    if (name == "origin") origin = val.ToLowerInvariant();
                    if (name == "host") r.Host = val.ToLowerInvariant();
                    if (name == "x-version") r.Version = val;
                    if (name == "x-editor") r.Editor = val;
                    if (name == "content-length") int.TryParse(val, out len);
                }
                if (key != "" && (r.Path == "/api/ndi/vivo" || r.Path == "/api/raton" || r.Path == "/api/midi")) { Live(client, s, r, key, origin); return; }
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

    // Vídeo NDI y ratón táctil por WebSocket: una sola conexión continua. El teléfono manda primero su PIN.
    // Con el vídeo, después manda un aviso por cada imagen mostrada.
    static void Live(TcpClient client, Stream s, Req r, string key, string origin)
    {
        if (origin != "" && origin != "http://" + r.Host) return; // otra web no puede usarlo
        client.NoDelay = true;
        var net = client.GetStream();
        string accept;
        using (var sha = SHA1.Create()) accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var head = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
        net.Write(head, 0, head.Length);
        int code = 200, op;
        try
        {
            Dictionary<string, object> q;
            var hello = ReadFrame(s, out op);
            try { q = Json.Parse(Encoding.UTF8.GetString(hello)); } catch (Exception) { q = null; }
            if (q == null) throw new DeckException("Los datos no son válidos");
            CheckPin(Json.Str(q, "pin") ?? "", r.Ip, ref code);
            if (r.Path == "/api/raton") { Touch(s); return; }
            if (r.Path == "/api/midi") { Midi(s, Json.Str(q, "puerto")); return; }
            string name = Json.Str(q, "fuente");
            int screen = 0;
            if (Json.Str(q, "pantalla") != "")
            {
                if (!Has("pantalla")) throw new DeckException("Añade antes un botón de pantalla del PC en el editor");
                screen = ScreenNumber(Json.Str(q, "pantalla"));
                SendFrame(net, 1, Encoding.ASCII.GetBytes("{\"pantallas\":" + Screens.All().Length + "}"));
            }

            var acks = new object();
            int pending = 0, n = 0;
            bool end = false;
            new Thread(delegate()
            {
                try
                {
                    int o;
                    while (true)
                    {
                        ReadFrame(s, out o);
                        if (o == 8) break;
                        if (o == 1) lock (acks) { pending--; Monitor.Pulse(acks); }
                    }
                }
                catch (Exception) { }
                lock (acks) { end = true; Monitor.Pulse(acks); }
            }) { IsBackground = true }.Start();
            while (true)
            {
                // Como mucho dos imágenes en camino: si la red se atasca se saltan cuadros en vez de acumular retraso.
                lock (acks)
                {
                    while (pending >= 2 && !end) Monitor.Wait(acks);
                    if (end) return;
                    pending++;
                }
                var img = screen > 0 ? Screens.Frame(screen, ref n) : Ndi.Frame(name, ref n);
                if (img == null) SendFrame(net, 1, Encoding.ASCII.GetBytes("{}"));
                else SendFrame(net, 2, img);
            }
        }
        catch (DeckException e)
        {
            SendFrame(net, 1, Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> { { "error", e.Message }, { "code", code } })));
            SendFrame(net, 8, new byte[0]);
        }
    }

    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
    static readonly string[] TouchKeys = { "Esc", "Tab", "Izquierda", "Arriba", "Abajo", "Derecha", "Backspace", "Enter" };

    // El ratón y la pantalla dan acceso a todo el PC: solo funcionan si el dueño añadió su botón en el editor.
    static bool Has(string type)
    {
        foreach (var b in Buttons())
            if (Json.Str(b, "tipo") == type || Json.Str(Hold(b), "tipo") == type) return true;
        return false;
    }
    static bool HasMouse() { return Has("raton") || Has("pantalla"); }

    static int ScreenNumber(string s)
    {
        int n;
        return int.TryParse(s, out n) && n > 0 && n <= 8 ? n : 1;
    }

    // Órdenes: c control,valor; n nota,fuerza (0 la suelta); p sigo aquí.
    static void Midi(Stream s, string name)
    {
        using (var port = new MidiPort(name))
            while (true)
            {
                int op, a, b;
                string t = Encoding.UTF8.GetString(ReadFrame(s, out op));
                if (op == 8) return;
                if (op != 1 || t == "") continue;
                var p = t.Substring(1).Split(',');
                if (p.Length != 2 || !int.TryParse(p[0], out a) || !int.TryParse(p[1], out b) || a < 0 || a > 127 || b < 0 || b > 127) continue;
                if (t[0] == 'c') port.Control(a, b);
                else if (t[0] == 'n') port.Note(a, b);
            }
    }

    // Lleva el puntero a un punto de una pantalla: número y posición de 0 a 10000.
    static void PointAt(string[] p)
    {
        int n, x, y;
        if (p.Length != 3 || !int.TryParse(p[0], out n) || !int.TryParse(p[1], out x) || !int.TryParse(p[2], out y)) return;
        var all = Screens.All();
        var b = all[Math.Max(1, Math.Min(n, all.Length)) - 1].Bounds;
        var v = WF.SystemInformation.VirtualScreen;
        double px = b.X + Math.Max(0, Math.Min(10000, x)) / 10000.0 * (b.Width - 1), py = b.Y + Math.Max(0, Math.Min(10000, y)) / 10000.0 * (b.Height - 1);
        // Mover, posición absoluta, sobre todas las pantallas.
        mouse_event(0x8000 | 0x4000 | 1, (int)Math.Ceiling((Math.Round(px) - v.X) * 65536 / v.Width), (int)Math.Ceiling((Math.Round(py) - v.Y) * 65536 / v.Height), 0, UIntPtr.Zero);
    }

    // Órdenes: m mover, w rueda, a ir a un punto, c clic (1 izquierdo, 2 derecho, 4 atrás, 5 adelante), d pulsar, u soltar, t texto, k tecla, p sigo aquí.
    static void Touch(Stream s)
    {
        if (!HasMouse()) throw new DeckException("Añade antes un botón de ratón táctil en el editor");
        var cfg = Config;
        bool held = false;
        try
        {
            while (true)
            {
                int op;
                string t = Encoding.UTF8.GetString(ReadFrame(s, out op));
                if (op == 8) return;
                if (op != 1 || t == "") continue;
                if (cfg != Config) { cfg = Config; if (!HasMouse()) return; }
                string a = t.Substring(1);
                int x = 0, y = 0;
                if (t[0] == 'm' || t[0] == 'w' || t[0] == 'c')
                {
                    var p = a.Split(',');
                    if (!int.TryParse(p[0], out x) || (p.Length > 1 && !int.TryParse(p[1], out y))) continue;
                    x = Math.Max(-2000, Math.Min(2000, x)); y = Math.Max(-2000, Math.Min(2000, y));
                }
                if (t[0] == 'a') PointAt(a.Split(','));
                else if (t[0] == 'c' && (x == 4 || x == 5)) mouse_event(0x80 | 0x100, 0, 0, x - 3, UIntPtr.Zero);
                else if (t[0] == 'm') mouse_event(1, x, y, 0, UIntPtr.Zero);
                else if (t[0] == 'w') mouse_event(0x800, 0, 0, x, UIntPtr.Zero);
                else if (t[0] == 'c' && x == 1) mouse_event(2 | 4, 0, 0, 0, UIntPtr.Zero);
                else if (t[0] == 'c' && x == 2) mouse_event(8 | 16, 0, 0, 0, UIntPtr.Zero);
                else if (t[0] == 'd' && !held) { held = true; mouse_event(2, 0, 0, 0, UIntPtr.Zero); }
                else if (t[0] == 'u' && held) { held = false; mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
                else if (t[0] == 't') Keys.Type(a);
                else if (t[0] == 'k' && Array.IndexOf(TouchKeys, a) >= 0) Keys.Press(a);
            }
        }
        finally { if (held) mouse_event(4, 0, 0, 0, UIntPtr.Zero); } // si se corta, no deja el botón pulsado
    }

    static void SendFrame(Stream net, int op, byte[] d)
    {
        int h = d.Length < 126 ? 2 : d.Length < 65536 ? 4 : 10;
        var b = new byte[h + d.Length];
        b[0] = (byte)(0x80 | op);
        b[1] = (byte)(h == 2 ? d.Length : h == 4 ? 126 : 127);
        for (int i = h - 1, v = d.Length; i > 1; i--, v >>= 8) b[i] = (byte)v;
        Buffer.BlockCopy(d, 0, b, h, d.Length);
        net.Write(b, 0, b.Length);
    }

    static byte[] ReadFrame(Stream s, out int op)
    {
        op = Next(s) & 15;
        int len = Next(s) & 127;
        if (len == 126) len = Next(s) << 8 | Next(s);
        if (len > 4096) throw new IOException();
        var mask = new byte[4];
        for (int i = 0; i < 4; i++) mask[i] = (byte)Next(s);
        var d = new byte[len];
        for (int i = 0; i < len; i++) d[i] = (byte)(Next(s) ^ mask[i & 3]);
        return d;
    }

    static int Next(Stream s)
    {
        int b = s.ReadByte();
        if (b < 0) throw new IOException();
        return b;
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
                {
                    var hold = Hold(b);
                    res.Add(new Dictionary<string, object> {
                        {"largo",hold == null ? null : Json.Str(hold,"texto")},
                        {"id",id++},{"texto",Json.Str(b,"texto")},{"icono",Json.Str(b,"icono")},{"color",Json.Str(b,"color")},
                        {"obs",Json.Str(b,"tipo")=="obs"},{"confirmar",Json.Str(b,"confirmar")=="True"} });
                }
                pages.Add(new Dictionary<string, object> { { "nombre", Json.Str(p, "nombre") }, { "botones", res } });
            }
            return Json.Write(new Dictionary<string, object> { { "paginas", pages }, { "version", version }, { "reposo", RestMinutes() }, { "reposoVisor", RestSignal() }, { "tema", Json.Str(Config, "tema") } });
        }
        if (method == "GET" && path == "/api/estado")
        {
            int vol = -1; bool mute = false, mic = false;
            try { vol = Audio.Volume(); mute = Audio.Muted(false); } catch (DeckException) { }
            try { mic = Audio.Muted(true); } catch (DeckException) { }
            var act = new List<bool>();
            var left = new Dictionary<string, object>();
            foreach (var b in Buttons())
            {
                string t = Json.Str(b, "tipo");
                int rest = t == "tiempo" ? Timers.Left(Json.Str(b, "texto"), Json.Str(b, "valor")) : -1;
                var hold = Hold(b);
                if (rest < 0 && hold != null && Json.Str(hold, "tipo") == "tiempo") rest = Timers.Left(Json.Str(hold, "texto"), Json.Str(hold, "valor"));
                if (rest >= 0) left[act.Count.ToString()] = rest;
                act.Add(t == "microfono" ? mic : t == "obs" ? Obs.IsActive(Json.Str(b, "valor")) : rest >= 0);
            }
            return Json.Write(new Dictionary<string, object> { { "version", version }, { "obs", Obs.Connected }, { "activos", act }, { "tiempos", left }, { "pagina", AutoPage() },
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
        if (method == "GET" && path == "/api/ndi") return Json.Write(Ndi.State());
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
        bool held = path.EndsWith("/largo");
        if (method == "POST" && path.StartsWith("/api/pulsar/") && int.TryParse(path.Substring(12, path.Length - 12 - (held ? 6 : 0)), out n))
        {
            // Si el panel cambió, el número podría ser ya el de otro botón.
            if (r.Version != "" && r.Version != version) { code = 409; throw new DeckException("El panel acaba de cambiar"); }
            var list = Buttons();
            if (n < 0 || n >= list.Count) throw new DeckException("Ese botón ya no existe. Recarga la página.");
            var act = held ? Hold(list[n]) : list[n];
            if (act == null) throw new DeckException("Ese botón no tiene segunda función. Recarga la página.");
            object v;
            act.TryGetValue("valor", out v);
            if (Json.Str(act, "tipo") == "tiempo") { Timers.Toggle(Json.Str(act, "texto"), v as string); return "{\"ok\":true}"; }
            if (Json.Str(act, "tipo") == "pantalla") return Json.Write(new Dictionary<string, object> { { "pantalla", ScreenNumber(v as string) } });
            if (Json.Str(act, "tipo") == "midi") return Json.Write(new Dictionary<string, object> { { "midi", v as string ?? "" } });
            if (Json.Str(act, "tipo") == "raton") return "{\"raton\":true}";
            if (Json.Str(act, "tipo") == "visor") return Json.Write(new Dictionary<string, object> { { "visor", v as string ?? "" } });
            Run(Json.Str(act, "tipo"), v);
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
