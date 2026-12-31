// MiDeck: convierte un teléfono en un panel de botones para este PC.
// Se compila con Compilar.cmd (usa el compilador de C# 5 incluido en Windows).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
using RX = System.Text.RegularExpressions;

[assembly: System.Reflection.AssemblyVersion(Updates.Version + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(Updates.Version + ".0")]

class DeckException : Exception { public DeckException(string m) : base(m) { } }
// El teléfono espera a que lo autoricen en el PC. Code es el número que muestran los dos.
class WaitException : DeckException
{
    public readonly string Code;
    public WaitException(string code) : base("Autoriza este teléfono en el PC") { Code = code; }
}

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
        0x21,0x22,0x23,0x24,0x25,0x26,0x27,0x28,0x2C,0x2D,0x2E,0x5B,0x5D,0x6F,0xAD,0xAE,0xAF,0xB0,0xB1,0xB2,0xB3 };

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
        m["NumPunto"] = 0x6E; m["NumPor"] = 0x6A; m["NumMas"] = 0x6B; m["NumMenos"] = 0x6D; m["NumEntre"] = 0x6F; m["Menu"] = 0x5D; m["Punto"] = 0xBE; m["Coma"] = 0xBC;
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

    // Entrada vacía de ratón: no mueve ni pulsa nada.
    public static void Nudge() { SendInput(1, new Input[1], Marshal.SizeOf(typeof(Input))); }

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

    // Deja una tecla pulsada o la suelta, para el mando de juegos.
    public static void Hold(string combo, bool down)
    {
        var codes = Parse(combo);
        if (!down) codes.Reverse();
        lock (Gate) foreach (var c in codes) Send(c, !down);
    }

    // Hace algo con Ctrl pulsado, como el zoom con la rueda.
    public static void WithCtrl(Action what)
    {
        lock (Gate)
        {
            Send(0x11, false);
            try { what(); } finally { Send(0x11, true); }
        }
    }

    // Nombre de una tecla, o null si no se puede usar en un atajo.
    public static string NameOf(int vk)
    {
        foreach (var k in Map) if (k.Value == vk) return k.Key;
        return null;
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

    public static string NameOf(string path)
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

    static string ExeOf(string path) { return path == "" ? "" : System.IO.Path.GetFileName(path).ToLowerInvariant(); }

    // Volumen y silencio de cada programa que suena, por el nombre de su archivo.
    public static Dictionary<string, int[]> ByExe()
    {
        var res = new Dictionary<string, int[]>();
        EachSession((path, v) =>
        {
            float x; bool m; int[] one; string exe = ExeOf(path);
            if (exe == "") return;
            v.Get(out x); v.GetMute(out m);
            if (!res.TryGetValue(exe, out one)) res[exe] = one = new[] { 0, 1 };
            one[0] = Math.Max(one[0], (int)Math.Round(x * 100)); if (!m) one[1] = 0;
        });
        return res;
    }

    public static List<object> Exes()
    {
        var res = new SortedDictionary<string, string>();
        EachSession((path, v) => { if (path != "") res[System.IO.Path.GetFileName(path)] = NameOf(path); });
        var list = new List<object>();
        foreach (var one in res) list.Add(new Dictionary<string, object> { { "exe", one.Key }, { "nombre", one.Value } });
        return list;
    }

    public static void SetExe(string exe, int level)
    {
        string id = ""; exe = exe.ToLowerInvariant();
        EachSession((path, v) => { if (ExeOf(path) == exe) id = Program.Hash(path.ToLowerInvariant()); });
        if (id == "") throw new DeckException("Ese programa no está usando el audio");
        SetApp(id, level);
    }

    // Los sonidos de Windows, que son los que hacen casi todas las notificaciones.
    public static void MuteSystem(bool on)
    {
#if PRUEBA
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "control.log"), "avisos " + on + "\r\n"); // las pruebas no tocan el PC
#else
        bool found = false; var g = Guid.Empty;
        EachSession((path, v) => { if (path == "") { found = true; v.SetMute(on, ref g); } });
        if (!found) throw new DeckException("Windows no deja cambiar ahora el sonido de sus avisos");
#endif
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

// Página «Mi OBS»: sale sola en el teléfono con las escenas y las fuentes de sonido que haya en OBS, y cambia con ellas.
// No está en config.json. Lo último que se vio queda en obs.json, para que la página no desaparezca al cerrar OBS.
static class ObsPage
{
    const int Most = 24;
    class Shot { public List<string> Scenes = new List<string>(), Audio = new List<string>(); public List<Dictionary<string, object>> Pages = new List<Dictionary<string, object>>(), Ready = new List<Dictionary<string, object>>(); public string Stamp = ""; }
    static volatile Shot now = new Shot();
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "obs.json");

    public static bool Wanted { get { return Json.Str(Json.Obj(Program.Config, "obs"), "pagina") != "False"; } }
    // Con esta opción, las escenas se preparan con un toque y pasan al aire con otro.
    public static bool Careful { get { return Json.Str(Json.Obj(Program.Config, "obs"), "preparar") == "True"; } }
    public static string Stamp { get { return Wanted ? now.Stamp : ""; } }
    public static int Scenes { get { return now.Scenes.Count; } }
    public static List<string> SceneNames { get { return now.Scenes; } }
    public static List<string> Audio { get { return now.Audio; } }

    static List<string> Names(Dictionary<string, object> d, string key)
    {
        var res = new List<string>(); object v;
        var list = d.TryGetValue(key, out v) && !(v is string) ? v as System.Collections.IEnumerable : null;
        if (list != null) foreach (var o in list) if (o is string && (string)o != "") res.Add((string)o);
        return res;
    }

    public static void Load()
    {
        try
        {
            if (!File.Exists(FileName)) return;
            var d = Json.Parse(File.ReadAllText(FileName, Encoding.UTF8));
            now = Make(Names(d, "escenas"), Names(d, "sonido"));
        }
        catch (Exception) { Program.Log("obs.json no se puede leer: se hará otra vez al conectar OBS."); }
    }

    // Lo llama la conexión con OBS cada pocos segundos.
    public static void Take(List<string> scenes, List<string> audio)
    {
        if (scenes.Count == 0) return; // OBS siempre tiene alguna: fue un fallo al leer
        var was = now;
        if (string.Join("\n", was.Scenes.ToArray()) == string.Join("\n", scenes.ToArray()) && string.Join("\n", was.Audio.ToArray()) == string.Join("\n", audio.ToArray())) return;
        now = Make(scenes, audio);
        try { File.WriteAllText(FileName, Json.Write(new Dictionary<string, object> { { "escenas", scenes }, { "sonido", audio } }), new UTF8Encoding(false)); }
        catch (Exception e) { Program.Log("No se pudo guardar obs.json: " + e.Message); }
    }

    static Dictionary<string, object> Button(string text, string icon, string color, string type, string value)
    {
        return new Dictionary<string, object> { { "texto", text }, { "icono", icon }, { "color", color }, { "tipo", type }, { "valor", value } };
    }

    static Shot Make(List<string> scenes, List<string> audio)
    {
        var s = new Shot { Scenes = scenes, Audio = audio };
        if (scenes.Count == 0) return s;
        s.Pages = Fill(scenes, audio, "escena:"); s.Ready = Fill(scenes, audio, "preparar:");
        s.Stamp = "-" + Program.Hash(string.Join("\n", scenes.ToArray()) + "\n\n" + string.Join("\n", audio.ToArray()));
        return s;
    }

    static List<Dictionary<string, object>> Fill(List<string> scenes, List<string> audio, string how)
    {
        var all = new List<object>(); var res = new List<Dictionary<string, object>>();
        foreach (string n in scenes) all.Add(Button(n, "escena", "#4da3ff", "obs", how + n));
        foreach (string n in audio) all.Add(Button(n, "micro", "#ff4d5e", "obs", "silenciar:" + n));
        all.Add(Button("Comprobar", "lista", "#f5b83d", "revisar", ""));
        all.Add(Button("Panel OBS", "mezcla", "#3ecf8e", "panelobs", ""));
        for (int i = 0; i < all.Count; i += Most)
            res.Add(new Dictionary<string, object> { { "nombre", i == 0 ? "Mi OBS" : "Mi OBS " + (i / Most + 1) }, { "botones", all.GetRange(i, Math.Min(Most, all.Count - i)) } });
        return res;
    }

    // Se pone detrás de la página con más botones de OBS; si no hay ninguna, al final.
    public static void Put(List<Dictionary<string, object>> pages, Func<Dictionary<string, object>, List<Dictionary<string, object>>> buttons)
    {
        var mine = Careful ? now.Ready : now.Pages;
        if (mine.Count == 0 || !Wanted) return;
        int at = -1, best = 0;
        for (int i = 0; i < pages.Count; i++)
        {
            int n = Json.Str(pages[i], "carpeta") != "" ? 0 : buttons(pages[i]).FindAll(b => Json.Str(b, "tipo") == "obs" || Json.Str(b, "tipo") == "panelobs").Count;
            if (n > best) { best = n; at = i; }
        }
        pages.InsertRange(at < 0 ? pages.Count : at + 1, mine);
    }

    static string Many(int n, string one, string more) { return n + " " + (n == 1 ? one : more); }

    public static string Text()
    {
        if (now.Scenes.Count == 0) return "OBS está conectado. Leyendo tus escenas…";
        string found = Many(now.Scenes.Count, "escena", "escenas") + " y " + Many(now.Audio.Count, "fuente de sonido", "fuentes de sonido");
        return "OBS está conectado: " + found + "." + (Wanted ? " Ya salen en el teléfono, en la página «Mi OBS»." : "");
    }
}

// Página «Mi ATEM»: sale sola en el teléfono al conectar un ATEM, con sus cámaras y sus nombres. Si ya hay un botón del panel del ATEM
// en las páginas propias, no hace falta y no sale, salvo que se pida. Lo último que se vio queda en atem.json.
static class AtemPage
{
    class Shot { public List<object> Cams = new List<object>(); public int Dsk; public Dictionary<string, object> Page; public string Stamp; }
    static volatile Shot now = Make(new List<object>(), 0);
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "atem.json");

    static bool Own()
    {
        foreach (var p in Program.Items(Program.Config, "paginas")) foreach (var b in Program.Items(p, "botones"))
            if (Json.Str(b, "tipo") == "panelatem" || Json.Str(Json.Obj(b, "largo"), "tipo") == "panelatem") return true;
        return false;
    }
    public static bool Shown
    {
        get
        {
            string v = Json.Str(Json.Obj(Program.Config, "atem"), "pagina");
            return Atem.Address != "" && v != "False" && (v == "True" || !Own());
        }
    }
    public static string Stamp { get { return Shown ? now.Stamp : ""; } }

    static Dictionary<string, object> Button(string text, string icon, string color, string type, string value)
    {
        return new Dictionary<string, object> { { "texto", text }, { "icono", icon }, { "color", color }, { "tipo", type }, { "valor", value } };
    }

    static Shot Make(List<object> cams, int dsk)
    {
        var all = new List<object>();
        foreach (Dictionary<string, object> c in cams) all.Add(Button(Json.Str(c, "nombre"), "foto", "#ff4d5e", "atem", "programa:" + Json.Str(c, "id")));
        if (cams.Count > 0) { all.Add(Button("CUT", "siguiente", "#f5b83d", "atem", "cut")); all.Add(Button("AUTO", "play", "#f5b83d", "atem", "auto")); }
        for (int i = 1; i <= dsk; i++) all.Add(Button(dsk > 1 ? "Rótulo " + i : "Rótulo", "chat", "#4da3ff", "atem", "dsk:" + i));
        all.Add(Button("Panel ATEM", "mezcla", "#3ecf8e", "panelatem", ""));
        if (cams.Count > 0) all.Add(Button("Luz de cámara", "vivo", "#ff4d5e", "luz", ""));
        if (cams.Count > 1)
        {
            // Pide confirmar: cambia de cámara sola, y un toque sin querer se vería en directo.
            string v = "10:corte:atem:orden"; foreach (Dictionary<string, object> c in cams) v += "\n" + Json.Str(c, "id");
            var b = Button("Automática", "girar", "#f5b83d", "realizacion", v); b["confirmar"] = true; all.Add(b);
        }
        return new Shot { Cams = cams, Dsk = dsk, Page = new Dictionary<string, object> { { "nombre", "Mi ATEM" }, { "botones", all } }, Stamp = "-" + Program.Hash(Json.Write(all)) };
    }

    public static void Load()
    {
        try
        {
            if (!File.Exists(FileName)) return;
            var d = Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)); int n, dsk; int.TryParse(Json.Str(d, "rotulos"), out dsk);
            var cams = Program.Items(d, "camaras").FindAll(c => int.TryParse(Json.Str(c, "id"), out n));
            now = Make(cams.ConvertAll(c => (object)c), Math.Max(0, Math.Min(4, dsk)));
        }
        catch (Exception) { Program.Log("atem.json no se puede leer: se hará otra vez al conectar el ATEM."); }
    }

    // Lo llama la conexión con el ATEM cada poco.
    public static void Take(List<object> cams, int dsk)
    {
        var was = now;
        if (cams.Count == 0 || was.Dsk == dsk && Json.Write(was.Cams) == Json.Write(cams)) return;
        now = Make(cams, dsk);
        try { File.WriteAllText(FileName, Json.Write(new Dictionary<string, object> { { "camaras", cams }, { "rotulos", dsk } }), new UTF8Encoding(false)); }
        catch (Exception e) { Program.Log("No se pudo guardar atem.json: " + e.Message); }
    }

    public static void Put(List<Dictionary<string, object>> pages) { if (Shown) pages.Add(now.Page); }
}

// Registro de avisos y errores (registro.txt), para saber qué falló. No guarda lo que se escribe ni lo que se copia.
static class Diary
{
    const int Most = 512 * 1024;
    static readonly object gate = new object();
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string FileName = Path.Combine(Dir, "registro.txt"), Old = Path.Combine(Dir, "registro.anterior.txt");
    static readonly DateTime began = DateTime.Now;
    static string last = ""; static int times;

    static string Now() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  "; }

    public static void Add(string s, int most)
    {
        s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
        if (s.Length > most) s = s.Substring(0, most) + "…";
        lock (gate)
        {
            if (s == last) { times++; return; }
            string line = (times > 0 ? Now() + "(el aviso anterior se repitió " + times + (times == 1 ? " vez)" : " veces)") + "\r\n" : "") + Now() + s + "\r\n";
            last = s; times = 0;
            try
            {
                var f = new FileInfo(FileName);
                if (f.Exists && f.Length > Most) { File.Delete(Old); File.Move(FileName, Old); }
                File.AppendAllText(FileName, line, new UTF8Encoding(false));
            }
            catch (Exception) { }
        }
    }

    // Quita lo que no debe salir de este PC: PIN, contraseña de OBS, carpeta del usuario y direcciones de red.
    public static string Clean(string s)
    {
        foreach (string secret in new[] { Program.Pin, Json.Str(Json.Obj(Program.Config, "obs"), "clave") }) if (secret != null && secret.Length > 3) s = s.Replace(secret, "••••");
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 3) s = System.Text.RegularExpressions.Regex.Replace(s, System.Text.RegularExpressions.Regex.Escape(home), "%USERPROFILE%", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return System.Text.RegularExpressions.Regex.Replace(s, "\\b(?!127\\.)\\d{1,3}\\.\\d{1,3}\\.\\d{1,3}\\.\\d{1,3}\\b", "x.x.x.x");
    }

    public static string Report()
    {
        string win = "Windows";
        try { using (var k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion")) if (k != null) win = k.GetValue("ProductName") + ", compilación " + k.GetValue("CurrentBuild"); } catch (Exception) { }
        string atem = Atem.Address == "" ? "sin configurar" : Atem.Connected ? "conectado, " + Atem.Product : Atem.Status();
        var lines = new string[0];
        lock (gate) try { if (File.Exists(FileName)) lines = File.ReadAllLines(FileName, Encoding.UTF8); } catch (Exception) { }
        int from = Math.Max(0, lines.Length - 80);
        return Clean("Informe de MiDeck " + Updates.Version + "\r\n" + win + "\r\nAbierto desde: " + began.ToString("yyyy-MM-dd HH:mm") +
            "\r\nOBS: " + (Program.Obs.Connected ? "conectado" : Program.Obs.Refused ? "contraseña rechazada" : "sin conexión") + "\r\nATEM: " + atem +
            "\r\nBotones: " + Program.Buttons().Count + "\r\n\r\nÚltimos avisos:\r\n" + (lines.Length == 0 ? "Ninguno" : string.Join("\r\n", lines, from, lines.Length - from)) + "\r\n");
    }
}

// Copias automáticas de los botones: una por cada día con cambios, las 14 últimas. No llevan la contraseña de OBS.
static class Copies
{
    const int Most = 14;
    static readonly object gate = new object();
    static readonly string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "copias");

    static bool Good(string day) { return System.Text.RegularExpressions.Regex.IsMatch(day, "^\\d{4}-\\d\\d-\\d\\d\\z"); }

    // Los días que tienen copia, el más reciente primero.
    static List<string> Days()
    {
        var res = new List<string>();
        if (Directory.Exists(Dir)) foreach (string f in Directory.GetFiles(Dir, "*.json")) if (Good(Path.GetFileNameWithoutExtension(f))) res.Add(Path.GetFileNameWithoutExtension(f));
        res.Sort(); res.Reverse();
        return res;
    }

    public static void Keep(string config)
    {
        try
        {
            var c = Json.Parse(config); var o = Json.Obj(c, "obs");
            if (o != null) o.Remove("clave");
            string text = Json.Write(c);
            lock (gate)
            {
                var days = Days();
                if (days.Count > 0 && File.ReadAllText(Path.Combine(Dir, days[0] + ".json"), Encoding.UTF8) == text) return;
                Directory.CreateDirectory(Dir);
                string file = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd") + ".json"), tmp = file + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                File.Delete(file); File.Move(tmp, file);
                days = Days();
                for (int i = Most; i < days.Count; i++) File.Delete(Path.Combine(Dir, days[i] + ".json"));
            }
        }
        catch (Exception e) { Program.Log("No se pudo guardar la copia del día: " + e.Message); }
    }

    public static List<object> List()
    {
        var res = new List<object>();
        lock (gate)
            foreach (string day in Days())
                try
                {
                    var pages = Program.Items(Json.Parse(File.ReadAllText(Path.Combine(Dir, day + ".json"), Encoding.UTF8)), "paginas"); int n = 0;
                    foreach (var p in pages) n += Program.Items(p, "botones").Count;
                    res.Add(new Dictionary<string, object> { { "dia", day }, { "paginas", pages.Count }, { "botones", n } });
                }
                catch (Exception) { } // una copia dañada no se ofrece
        return res;
    }

    public static string Get(string day)
    {
        lock (gate)
        {
            if (!Good(day) || !File.Exists(Path.Combine(Dir, day + ".json"))) throw new DeckException("Esa copia ya no existe");
            return File.ReadAllText(Path.Combine(Dir, day + ".json"), Encoding.UTF8);
        }
    }

    // Todo el texto de las copias, para no borrar un sonido que todavía use alguna.
    public static string All()
    {
        var s = new StringBuilder();
        lock (gate) foreach (string day in Days()) s.Append(File.ReadAllText(Path.Combine(Dir, day + ".json"), Encoding.UTF8));
        return s.ToString();
    }
}

// Página «Favoritos»: los botones marcados en el editor y los que más se usan. No está en config.json.
// Los más usados se eligen una vez al día, para que no cambien de sitio mientras se trabaja.
static class Favs
{
    const int Most = 12, Least = 4; const double Enough = 3;
    static readonly object gate = new object();
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "usos.json");
    static readonly Dictionary<string, double> count = new Dictionary<string, double>();
    static HashSet<string> chosen = new HashSet<string>();
    static string day = ""; static bool dirty; static DateTime saved;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Dictionary<string, object>, string> keys = new System.Runtime.CompilerServices.ConditionalWeakTable<Dictionary<string, object>, string>();

    static string Mode { get { return Json.Str(Program.Config, "favoritos"); } }
    static string Key(Dictionary<string, object> b)
    {
        return keys.GetValue(b, x => { object v; x.TryGetValue("valor", out v); return Program.Hash(Json.Str(x, "tipo") + "\n" + Json.Write(v) + "\n" + Json.Str(x, "texto")); });
    }
    public static string Stamp { get { if (Mode != "") return ""; lock (gate) { var l = new List<string>(chosen); l.Sort(); return l.Count == 0 ? "" : "-" + Program.Hash(string.Join(",", l.ToArray())); } } }

    public static void Load()
    {
        try
        {
            if (!File.Exists(FileName)) return;
            var d = Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)); object v;
            lock (gate)
            {
                day = Json.Str(d, "dia");
                var c = Json.Obj(d, "cuenta");
                if (c != null) foreach (var one in c) count[one.Key] = Convert.ToDouble(one.Value, System.Globalization.CultureInfo.InvariantCulture);
                if (d.TryGetValue("elegidos", out v) && v is System.Collections.IEnumerable && !(v is string)) foreach (var o in (System.Collections.IEnumerable)v) if (o is string) chosen.Add((string)o);
            }
        }
        catch (Exception) { Program.Log("usos.json no se puede leer: la página Favoritos empieza de cero."); }
    }

    public static void Save(bool now)
    {
        lock (gate)
        {
            if (!dirty || (!now && (DateTime.UtcNow - saved).TotalSeconds < 30)) return;
            dirty = false; saved = DateTime.UtcNow;
            try { File.WriteAllText(FileName, Json.Write(new Dictionary<string, object> { { "dia", day }, { "cuenta", count }, { "elegidos", new List<string>(chosen) } }), new UTF8Encoding(false)); }
            catch (Exception e) { Program.Log("No se pudo guardar usos.json: " + e.Message); }
        }
    }

    public static void Used(Dictionary<string, object> b)
    {
        lock (gate) { double n; string k = Key(b); count.TryGetValue(k, out n); count[k] = n + 1; dirty = true; }
        Save(false);
    }

    static void Choose(List<Dictionary<string, object>> all)
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (day == today && (chosen.Count > 0 || !dirty)) return;
        if (day != today)
        {
            // Lo que se usaba hace semanas va perdiendo peso.
            if (day != "") foreach (string k in new List<string>(count.Keys)) if ((count[k] *= 0.95) < 0.3) count.Remove(k);
            day = today; dirty = true;
        }
        var here = new HashSet<string>(); double n;
        foreach (var b in all)
        {
            string t = Json.Str(b, "tipo"), k = Key(b);
            if (t != "energia" && t != "info" && count.TryGetValue(k, out n) && n >= Enough) here.Add(k);
        }
        var best = new List<string>(here);
        best.Sort((x, y) => count[y] != count[x] ? count[y].CompareTo(count[x]) : string.CompareOrdinal(x, y));
        if (best.Count > Most) best.RemoveRange(Most, best.Count - Most);
        var res = best.Count >= Least ? new HashSet<string>(best) : new HashSet<string>();
        if (!res.SetEquals(chosen)) { chosen = res; dirty = true; }
    }

    // La pone la primera. Los botones van en el mismo orden que en sus páginas.
    public static void Put(List<Dictionary<string, object>> pages, Func<Dictionary<string, object>, List<Dictionary<string, object>>> buttons)
    {
        string mode = Mode;
        if (mode == "no") return;
        var all = new List<Dictionary<string, object>>(); var seen = new HashSet<string>(); var list = new List<object>();
        foreach (var p in pages) all.AddRange(buttons(p));
        foreach (var b in all) if (Json.Str(b, "favorito") == "True" && list.Count < 24 && seen.Add(Key(b))) list.Add(b);
        if (mode == "") lock (gate)
        {
            Choose(all);
            foreach (var b in all) if (list.Count < Most && chosen.Contains(Key(b)) && seen.Add(Key(b))) list.Add(b);
        }
        if (list.Count == 0) return;
        string name = pages.Exists(p => Json.Str(p, "nombre") == "Favoritos") ? "Más usados" : "Favoritos";
        pages.Insert(0, new Dictionary<string, object> { { "nombre", name }, { "generada", true }, { "botones", list } });
    }
}

// Botones deslizador: volumen del PC, de un programa o de una fuente de OBS, y brillo.
static class Level
{
    public static void Check(string v)
    {
        if (v == "volumen" || v == "brillo" || (v.StartsWith("obs:") && v.Length > 4)) return;
        if (v.StartsWith("programa:") && v.Length > 13 && v.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && v.IndexOfAny(Path.GetInvalidFileNameChars(), 9) < 0) return;
        throw new DeckException("elige qué cambia el deslizador");
    }

    // Nivel de 0 a 100, o -1 si ahora no se puede cambiar. "apps" guarda la lista de programas mientras se atiende una consulta.
    public static Dictionary<string, object> State(string v, ref Dictionary<string, int[]> apps)
    {
        var res = new[] { -1, 0 };
        try
        {
            if (v == "volumen") res = new[] { Audio.Volume(), Audio.Muted(false) ? 1 : 0 };
            else if (v == "brillo") res[0] = Bright.Quick();
            else if (v.StartsWith("obs:")) res = Program.Obs.LevelOf(v.Substring(4));
            else { if (apps == null) apps = Audio.ByExe(); int[] one; if (apps.TryGetValue(v.Substring(9).ToLowerInvariant(), out one)) res = one; }
        }
        catch (DeckException) { }
        return new Dictionary<string, object> { { "v", res[0] }, { "mudo", res[1] == 1 } };
    }

    public static void Set(string v, int n)
    {
        n = Math.Max(0, Math.Min(100, n));
        if (v == "volumen") Audio.SetVolume(n);
        else if (v == "brillo") Bright.Set(0, n);
        else if (v.StartsWith("obs:")) Program.Obs.Set("volumen", v.Substring(4), n, 0);
        else Audio.SetExe(v.Substring(9), n);
    }

    // Un toque sin deslizar silencia o vuelve a activar.
    public static void Toggle(string v)
    {
        if (v == "volumen") Audio.ToggleMute(false);
        else if (v == "brillo") throw new DeckException("Desliza el dedo hacia arriba o abajo para cambiar el brillo");
        else if (v.StartsWith("obs:")) Program.Obs.Do("silenciar:" + v.Substring(4));
        else Audio.SetExe(v.Substring(9), -1);
    }
}

// Avisa cuando en OBS se empieza o se deja de grabar o emitir, o cambia la escena.
static class ObsWatch
{
    static bool known, rec, live; static string scene = ""; static DateTime lost = DateTime.MaxValue;

    // Con cámaras o acciones unidas a escenas se mira más a menudo.
    public static bool Fast { get { return AtemLink.Any || Auto.WantsScenes || Stage.Lamps; } }

    static void Recording(bool on) { if (rec == on) return; rec = on; Auto.Happened(on ? "graba" : "nograba", ""); }
    static void Live(bool on) { if (live == on) return; live = on; Auto.Happened(on ? "emite" : "noemite", ""); }

    public static void Step(bool r, bool l, string s)
    {
        lost = DateTime.MaxValue;
        // La primera vez solo se apunta: lo que ya estaba en marcha no cuenta.
        if (!known) { known = true; rec = r; live = l; scene = s; return; }
        Recording(r); Live(l); Scene(s);
    }

    public static void Scene(string s)
    {
        Report.Scene(s);
        if (s == "" || s == scene) return;
        bool had = scene != ""; scene = s;
        if (had) { AtemLink.Go(s); Auto.Happened("escenaobs", s); }
    }

    // Sin conexión. Si OBS no vuelve en 10 segundos, la grabación y el directo se dan por terminados.
    public static void Gone()
    {
        if (!known) return;
        Report.Missing();
        scene = "";
        if (lost == DateTime.MaxValue) lost = DateTime.UtcNow;
        if ((DateTime.UtcNow - lost).TotalSeconds > 10) { Recording(false); Live(false); Report.Stop(); }
    }
}

// Pone en el ATEM la cámara elegida para cada escena de OBS.
static class AtemLink
{
    static readonly object gate = new object();
    static string want; static bool busy;

    static Dictionary<string, object> Map { get { return Json.Obj(Json.Obj(Program.Config, "atem"), "escenas"); } }
    public static bool Any { get { var m = Map; return m != null && m.Count > 0 && Atem.Address != ""; } }

    public static void Go(string scene)
    {
        if (!Any) return;
        string id = Json.Str(Map, scene);
        if (id == "") return;
        lock (gate)
        {
            want = (Json.Str(Json.Obj(Program.Config, "atem"), "mezcla") == "True" ? "mezcla:" : "programa:") + id;
            if (busy) return;
            busy = true;
        }
        new Thread(Work) { IsBackground = true }.Start();
    }

    static void Work()
    {
        while (true)
        {
            string v;
            lock (gate) { v = want; want = null; if (v == null) { busy = false; return; } }
            // Durante una transición, el ATEM no acepta otra: se espera un poco, salvo que ya se pida otra cámara.
            for (int i = 0; ; i++)
            {
                try { if (!Atem.On("programa:" + v.Split(':')[1])) Atem.Do(v); break; }
                catch (DeckException e) { if (i >= 20 || !Atem.On("auto")) { Program.Log("Cámara según la escena: " + e.Message); break; } }
                catch (Exception e) { Program.Log("Cámara según la escena: " + e.Message); break; }
                lock (gate) if (want != null) break;
                Thread.Sleep(150);
            }
        }
    }
}

// Realización automática: cambia sola entre varias cámaras del ATEM o escenas de OBS. Se para en cuanto alguien pone otra a mano.
// El valor es "segundos:corte o mezcla:atem u obs:orden o azar" y, en las líneas siguientes, cada cámara o escena.
static class Director
{
    static readonly object gate = new object(); static readonly Random dice = new Random();
    static string running; static int turn;

    static List<string> Read(string v, out int secs, out string[] how)
    {
        var l = new List<string>((v ?? "").Split('\n')); how = l[0].Split(':'); l.RemoveAt(0); secs = 0;
#if PRUEBA
        const int Least = 1;
#else
        const int Least = 3;
#endif
        if (how.Length != 4 || !int.TryParse(how[0], out secs) || secs < Least || secs > 600) throw new DeckException("la realización automática cambia cada 3 a 600 segundos");
        if (how[1] != "corte" && how[1] != "mezcla" || how[2] != "atem" && how[2] != "obs" || how[3] != "orden" && how[3] != "azar") throw new DeckException("no se entiende la realización automática");
        l.RemoveAll(x => x.Trim() == ""); int n; bool atem = how[2] == "atem";
        if (l.Count < 2 || l.Count > 20 || new HashSet<string>(l).Count != l.Count) throw new DeckException(atem ? "elige al menos dos cámaras para la realización automática" : "elige al menos dos escenas para la realización automática");
        if (atem && l.Exists(x => x.Length > 5 || !int.TryParse(x, out n) || n < 0)) throw new DeckException("no se entiende la realización automática");
        return l;
    }
    public static void Check(string v) { int s; string[] h; Read(v, out s, out h); }
    public static bool On(string v) { lock (gate) return running != null && running == v; }

    static string Now(bool atem)
    {
        if (atem) return Atem.Connected ? Atem.Live.ToString() : null;
        return Program.Obs.Connected ? Program.Obs.Scene : null;
    }

    public static string Toggle(string v)
    {
        int secs, me; string[] how; var list = Read(v, out secs, out how); bool atem = how[2] == "atem";
        lock (gate)
        {
            if (running == v) { running = null; turn++; return "Realización automática parada"; }
            if (Now(atem) == null) throw new DeckException(atem ? "Sin conexión con el ATEM" : "Sin conexión con OBS");
            running = v; me = ++turn;
        }
        new Thread(delegate()
        {
            string why;
            try { why = Work(me, list, secs, how); }
            catch (DeckException e) { why = e.Message; }
            catch (Exception e) { why = e.Message; }
            lock (gate) { if (turn != me) return; Macros.Tell("Realización automática parada: " + why); running = null; }
            Program.Log("Realización automática parada: " + why);
        }) { IsBackground = true }.Start();
        return "Realización automática en marcha. Se para al poner otra cámara a mano";
    }

    static string Work(int me, List<string> list, int secs, string[] how)
    {
        // Se cuentan los cambios: así se nota también si alguien pone otra cámara justo a la vez.
        bool atem = how[2] == "atem"; int cuts = Atem.Cuts; string held = Now(atem);
        var next = DateTime.UtcNow.AddSeconds(list.Contains(held) ? secs : 0);
        while (true)
        {
            Thread.Sleep(100);
            lock (gate) if (turn != me) return "";
            string now = Now(atem);
            if (now == null) return atem ? "se perdió la conexión con el ATEM" : "se perdió la conexión con OBS";
            if (now != held || atem && Atem.Cuts != cuts) return "alguien ha puesto otra cámara";
            // Si alguien está haciendo una transición, se espera a ver cómo acaba.
            if (DateTime.UtcNow < next || atem && Atem.On("auto")) continue;
            int at = list.IndexOf(held); string to = list[(at + 1) % list.Count];
            if (how[3] == "azar") { var rest = list.FindAll(x => x != held); to = rest[dice.Next(rest.Count)]; }
            lock (gate) if (turn != me) return "";
            if (atem) Atem.Do((how[1] == "mezcla" ? "mezcla:" : "programa:") + to); else Program.Obs.Set("escena", to, 1, 0);
            var late = DateTime.UtcNow.AddSeconds(12);
            while ((now = Now(atem)) != to)
            {
                lock (gate) if (turn != me) return "";
                if (now != null && now != held || atem && Atem.Cuts > cuts + 1) return "alguien ha puesto otra cámara";
                if (now == null || DateTime.UtcNow > late) return atem ? "el ATEM no cambió de cámara" : "OBS no cambió de escena";
                Thread.Sleep(50);
            }
            cuts++; held = to; next = DateTime.UtcNow.AddSeconds(secs);
        }
    }
}

// Escaleta: el orden del programa por bloques. Cada bloque es "segundos\nnombre" y, en las líneas siguientes, lo que hace al empezar
// (cámara del ATEM, escena de OBS o rótulo). La lleva quien dirige; el presentador y los camarógrafos ven qué toca y qué sigue.
static class Rundown
{
    class Block { public int Secs; public string Name; public List<string> Steps; }
    static readonly object gate = new object(), doing = new object();
    static List<Block> plan; static string key = "", fault = ""; static int at = -1; static bool practice; static DateTime began, turned;

    static List<Block> Read(object value)
    {
        var list = value as System.Collections.IEnumerable; var res = new List<Block>();
        if (list == null || value is string) throw new DeckException("añade al menos un bloque a la escaleta");
        foreach (var o in list)
        {
            var l = new List<string>((o as string ?? "").Split('\n')); int s;
            if (l.Count < 2 || !int.TryParse(l[0], out s) || s < 0 || s > 14400) throw new DeckException("cada bloque de la escaleta puede durar 4 horas como mucho");
            if (l[1].Trim() == "" || l[1].Length > 60) throw new DeckException("cada bloque de la escaleta necesita un nombre de 60 letras como mucho");
            res.Add(new Block { Secs = s, Name = l[1].Trim(), Steps = l.GetRange(2, l.Count - 2) });
        }
        if (res.Count == 0 || res.Count > 60) throw new DeckException("la escaleta puede tener de 1 a 60 bloques");
        return res;
    }
    public static void Check(object value)
    {
        foreach (var b in Read(value))
        {
            if (b.Steps.Count > 6) throw new DeckException("cada bloque puede hacer 6 cosas como mucho");
            foreach (string s in b.Steps) { string kind, arg; Macros.Split(s, out kind, out arg); if (kind != "atem" && kind != "obs" && kind != "rotulo") throw new DeckException("un bloque de la escaleta solo puede usar el ATEM, OBS y rótulos"); Program.CheckAction(kind, arg); }
        }
    }

    static object Value(Dictionary<string, object> b) { object v; b.TryGetValue("valor", out v); return v; }
    public static string Key(Dictionary<string, object> b) { return Program.Hash(Json.Str(b, "texto") + "\n" + Json.Write(Value(b))); }
    public static bool On(Dictionary<string, object> b) { lock (gate) if (at < 0) return false; string k = Key(b); lock (gate) return at >= 0 && k == key; }

    static Dictionary<string, object> Find(string k)
    {
        foreach (var b in Program.Buttons())
        {
            if (Json.Str(b, "tipo") == "escaleta" && Key(b) == k) return b;
            var h = Program.Hold(b); if (Json.Str(h, "tipo") == "escaleta" && Key(h) == k) return h;
        }
        return null;
    }

    static int Secs(DateTime from) { return (int)Math.Floor((DateTime.UtcNow - from).TotalSeconds); }

    // La que está en marcha se sigue viendo aunque se cambie en el editor: el cambio vale desde la próxima vez que se empiece.
    public static Dictionary<string, object> State(string k)
    {
        lock (gate)
        {
            bool mine = at >= 0 && k == key; var b = mine ? null : Find(k);
            if (!mine && b == null) throw new DeckException("Esa escaleta ha cambiado en el PC. Ciérrala y ábrela otra vez");
            var list = mine ? plan : Read(Value(b)); var rows = new List<object>(); int total = 0, before = 0;
            for (int i = 0; i < list.Count; i++) { rows.Add(new Dictionary<string, object> { { "nombre", list[i].Name }, { "dura", list[i].Secs } }); total += list[i].Secs; if (mine && i < at) before += list[i].Secs; }
            var d = new Dictionary<string, object> { { "bloques", rows }, { "total", total }, { "en", mine ? at : -1 }, { "otra", !mine && at >= 0 }, { "ensayo", mine && practice }, { "haria", mine && practice ? Would(list[at]) : "" }, { "fallo", mine ? fault : "" } };
            if (mine)
            {
                int gone = Secs(turned), late = (int)Math.Round((turned - began).TotalSeconds) - before + (list[at].Secs > 0 ? Math.Max(0, gone - list[at].Secs) : gone);
                d["lleva"] = gone; d["desfase"] = late;
            }
            return d;
        }
    }

    // "from" es el bloque que veía quien pulsa: si dos teléfonos pulsan a la vez, solo se avanza uno.
    public static void Do(string k, string what, int from, int to)
    {
        Block now; int me;
        lock (gate)
        {
            if (what == "empezar" || what == "ensayar")
            {
                bool dry = what == "ensayar";
                if (at >= 0 && k == key && practice == dry) return;
                if (dry && at >= 0 && !practice) throw new DeckException("Hay una escaleta en marcha. Termínala antes de ensayar");
                var b = Find(k); if (b == null) throw new DeckException("Esa escaleta ha cambiado en el PC. Ciérrala y ábrela otra vez");
                plan = Read(Value(b)); key = k; at = 0; practice = dry; began = turned = DateTime.UtcNow;
            }
            else
            {
                if (at < 0 || k != key) throw new DeckException("La escaleta ya no está en marcha");
                if (from != at) return;
                if (what == "siguiente") to = at + 1; else if (what != "ir") to = plan.Count;
                if (what == "ir" && (to < 0 || to >= plan.Count)) throw new DeckException("Ese bloque no existe");
                if (to >= plan.Count) { at = -1; fault = ""; return; }
                at = to; turned = DateTime.UtcNow;
            }
            fault = ""; now = plan[at]; me = at;
            if (practice) return;
        }
        ThreadPool.QueueUserWorkItem(delegate { Chapters.Block(now.Name); });
        if (now.Steps.Count > 0) new Thread(delegate() { Fire(now, me); }) { IsBackground = true }.Start();
    }

    // En el ensayo corren los tiempos, pero no se toca nada: solo se dice qué se haría.
    static string Would(Block b)
    {
        var all = new List<string>();
        foreach (string s in b.Steps)
        {
            string kind, arg; Macros.Split(s, out kind, out arg); var p = arg.Split(new[] { ':' }, 2); string last = p.Length > 1 ? p[1] : "";
            if (kind == "rotulo") all.Add(arg.Trim() == "" ? "quitar el rótulo de nombre" : "rótulo de " + arg.Split('|')[0].Trim());
            else if (kind == "obs" && p[0] == "escena") all.Add("escena " + last);
            else if (kind == "atem" && (p[0] == "programa" || p[0] == "mezcla")) all.Add("ATEM: " + Atem.Title(last) + (p[0] == "mezcla" ? ", con transición" : ""));
            else if (kind == "atem" && p[0] == "rotulo") all.Add((last.EndsWith(":no") ? "quitar" : "poner") + " el DSK " + last.Split(':')[0]);
            else all.Add((kind == "obs" ? "OBS: " : "ATEM: ") + arg);
        }
        return string.Join(" · ", all.ToArray());
    }

    // Si algo falla se sigue con lo demás: en directo es mejor que falte el rótulo a que falte también la cámara.
    static void Fire(Block b, int me)
    {
        var bad = new List<string>();
        lock (doing)
            foreach (string s in b.Steps)
            {
                lock (gate) if (at != me || plan[at] != b) return;
                string kind, arg; Macros.Split(s, out kind, out arg);
                try { Program.Run(kind, arg); }
                catch (DeckException e) { if (!bad.Contains(e.Message)) bad.Add(e.Message); }
                catch (Exception e) { bad.Add("no se pudo hacer un paso"); Program.Log("Escaleta: " + e.Message); }
            }
        if (bad.Count == 0) return;
        string all = string.Join(". ", bad.ToArray()); Program.Log("Escaleta, " + b.Name + ": " + all);
        lock (gate) if (at == me && plan[at] == b) fault = all;
    }

    // Lo que ve el equipo, o null si no hay ninguna en marcha.
    public static Dictionary<string, object> Team()
    {
        lock (gate)
        {
            if (at < 0) return null;
            int gone = Secs(turned);
            return new Dictionary<string, object> { { "ensayo", practice }, { "ahora", plan[at].Name }, { "sigue", at + 1 < plan.Count ? plan[at + 1].Name : "" }, { "lleva", gone }, { "queda", plan[at].Secs > 0 ? (object)(plan[at].Secs - gone) : null } };
        }
    }
}

// Gráficos para el público: una página transparente que OBS muestra como fuente de navegador, con los rótulos de nombre y la cuenta atrás de inicio.
// OBS pregunta varias veces por segundo qué tiene que verse. Solo lleva lo que sale en pantalla, así que en este PC no pide el PIN.
static class Graphic
{
    public const string Source = "MiDeck gráficos";
    static readonly object gate = new object();
    static string name = "", role = "", color = "#e0182d", side = "izq"; static int number; static DateTime until = DateTime.MinValue;
    static string count = "", words = ""; static DateTime ends; static int turn; static long looked;

    // Rótulos. El valor es una lista: primero "segundos\ncolor\nlado" y después una persona en cada línea, "nombre\ncargo". Con 0 segundos no se quita solo.
    class Look { public int Secs = 8; public string Color = "#e0182d", Side = "izq"; }
    static List<string> Read(object value, out Look look)
    {
        var list = value as System.Collections.IEnumerable; var res = new List<string>(); look = new Look();
        if (list == null || value is string) throw new DeckException("los rótulos deben ser una lista");
        foreach (var o in list) res.Add(o as string ?? "");
        var p = res.Count > 0 ? res[0].Split('\n') : new string[0];
        if (p.Length != 3 || !int.TryParse(p[0], out look.Secs) || look.Secs < 0 || look.Secs > 600 || p[1] != "" && !IsColor(p[1]) || p[2] != "izq" && p[2] != "der") throw new DeckException("los rótulos pueden durar de 0 a 600 segundos");
        look.Color = p[1]; look.Side = p[2]; res.RemoveAt(0);
        return res;
    }
    public static void Check(object value)
    {
        Look look; var all = Read(value, out look);
        if (all.Count > 60) throw new DeckException("un botón de rótulos puede tener 60 personas como mucho");
        foreach (string s in all) CheckOne(s);
    }
    static void CheckOne(string s)
    {
        var p = s.Split('\n');
        if (p.Length > 2 || p[0].Trim() == "" || p[0].Length > 60 || p.Length > 1 && p[1].Length > 80) throw new DeckException("cada rótulo necesita un nombre de 60 letras como mucho y un cargo de 80");
    }
    // En macros y escaletas es un solo paso: "nombre|cargo". Vacío, quita el que haya. Usa el estilo del primer botón de rótulos.
    public static void CheckStep(string v) { if (v.Trim() != "") CheckOne(Lines(v)); }
    static string Lines(string v) { var p = v.Split(new[] { '|' }, 2); return p[0].Trim() + "\n" + (p.Length > 1 ? p[1].Trim() : ""); }
    static Dictionary<string, object> Button(Func<Dictionary<string, object>, bool> ok)
    {
        foreach (var b in Program.Buttons()) foreach (var x in new[] { b, Program.Hold(b) }) if (x != null && Json.Str(x, "tipo") == "rotulos" && ok(x)) return x;
        return null;
    }
    static object Value(Dictionary<string, object> b) { object v; b.TryGetValue("valor", out v); return v; }
    public static void Step(string v)
    {
        if (v.Trim() == "") { Hide(); return; }
        var b = Button(x => true); var look = new Look(); if (b != null) Read(Value(b), out look);
        Show(Lines(v), look);
    }

    static bool Up { get { return DateTime.UtcNow < until; } }
    static void Show(string s, Look look)
    {
        CheckOne(s); var p = s.Split('\n');
        lock (gate) { name = p[0].Trim(); role = p.Length > 1 ? p[1].Trim() : ""; color = look.Color; side = look.Side; number++; until = look.Secs == 0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(look.Secs); }
    }
    static void Hide() { lock (gate) until = DateTime.MinValue; }
    static int Now(List<string> all) { lock (gate) return Up ? all.FindIndex(s => { var p = s.Split('\n'); return p[0].Trim() == name && (p.Length > 1 ? p[1].Trim() : "") == role; }) : -1; }
    public static bool On(object value) { Look l; try { return Now(Read(value, out l)) >= 0; } catch (DeckException) { return false; } }

    // Con una sola persona el botón la pone y la quita; con más, abre la lista en el teléfono.
    public static Dictionary<string, object> Press(Dictionary<string, object> b)
    {
        Look look; var all = Read(Value(b), out look);
        if (all.Count != 1) return new Dictionary<string, object> { { "rotulos", Rundown.Key(b) }, { "titulo", Json.Str(b, "texto") } };
        bool on = Now(all) >= 0; if (on) Hide(); else Show(all[0], look);
        return new Dictionary<string, object> { { "pronto", true }, { "mensaje", on ? "Rótulo quitado" : Told("Rótulo en pantalla") } };
    }
    public static bool Seen { get { return DateTime.UtcNow.Ticks - Interlocked.Read(ref looked) < TimeSpan.TicksPerSecond * 3; } }
    static string Told(string ok) { return Seen ? ok : "OBS no está mostrando los gráficos de MiDeck. Añádelos desde el editor"; }

    static Dictionary<string, object> Find(string key) { var b = Button(x => Rundown.Key(x) == key); if (b == null) throw new DeckException("Esos rótulos han cambiado en el PC. Ciérralos y ábrelos otra vez"); return b; }
    public static Dictionary<string, object> List(string key)
    {
        Look look; var all = Read(Value(Find(key)), out look); var rows = new List<object>();
        foreach (string s in all) { var p = s.Split('\n'); rows.Add(new Dictionary<string, object> { { "nombre", p[0] }, { "cargo", p.Length > 1 ? p[1] : "" } }); }
        int at = Now(all);
        lock (gate) return new Dictionary<string, object> { { "personas", rows }, { "en", at }, { "ahora", Up ? name : "" }, { "visto", Seen } };
    }
    public static void Do(string key, Dictionary<string, object> q)
    {
        Look look; var all = Read(Value(Find(key)), out look); int n;
        if (Json.Str(q, "quitar") == "True") { Hide(); return; }
        if (Json.Str(q, "nombre") != "") { Show(Json.Str(q, "nombre").Replace("\n", " ") + "\n" + Json.Str(q, "cargo").Replace("\n", " "), look); return; }
        if (!int.TryParse(Json.Str(q, "n"), out n) || n < 0 || n >= all.Count) throw new DeckException("Elige a alguien de la lista");
        Show(all[n], look);
    }

    // Cuenta atrás de inicio: "segundos\ntexto\nacción". La acción se hace al llegar a cero: "atem:…", "obs:…" o nada.
    static int Parse(string v, out string text, out string act)
    {
        var p = v.Split('\n'); int s;
        if (p.Length != 3 || !int.TryParse(p[0], out s) || s < 5 || s > 7200) throw new DeckException("la cuenta atrás puede durar de 5 segundos a 2 horas");
        if (p[1].Length > 40) throw new DeckException("el texto de la cuenta atrás puede tener 40 letras como mucho");
        text = p[1].Trim(); act = p[2];
        return s;
    }
    public static void CheckCount(string v)
    {
        string text, act; Parse(v, out text, out act); if (act == "") return;
        string kind, arg; Macros.Split(act, out kind, out arg);
        if (kind != "atem" && kind != "obs") throw new DeckException("al llegar a cero solo se puede usar el ATEM u OBS");
        Program.CheckAction(kind, arg);
    }
    public static int Left(string v) { lock (gate) return count != "" && count == v ? Math.Max(0, (int)Math.Ceiling((ends - DateTime.UtcNow).TotalSeconds)) : -1; }
    public static string Toggle(string v)
    {
        string text, act; int s = Parse(v, out text, out act), me;
        lock (gate)
        {
            me = ++turn;
            if (count == v) { count = ""; return "Cuenta atrás quitada"; }
            count = v; words = text; ends = DateTime.UtcNow.AddSeconds(s);
        }
        new Thread(delegate() { Wait(me, act); }) { IsBackground = true }.Start();
        return Told("Cuenta atrás en pantalla");
    }
    // Mantener pulsado el botón: un minuto más, porque un directo no siempre empieza a su hora.
    public static string More(string v)
    {
        lock (gate) { if (count != v || ends <= DateTime.UtcNow) throw new DeckException("La cuenta atrás no está en marcha"); ends = ends.AddMinutes(1); }
        return "Un minuto más";
    }
    static void Wait(int me, string act)
    {
        while (true)
        {
            Thread.Sleep(50);
            lock (gate) { if (turn != me) return; if (DateTime.UtcNow >= ends) break; }
        }
        if (act != "")
        {
            string kind, arg; Macros.Split(act, out kind, out arg);
            try { Program.Run(kind, arg); }
            catch (Exception e) { string why = e is DeckException ? e.Message : "no se pudo hacer el cambio"; Program.Log("Cuenta atrás: " + why); Macros.Tell("Cuenta atrás terminada, pero " + why); }
        }
        Thread.Sleep(1500);
        lock (gate) if (turn == me) count = "";
    }

    // Aspecto común de los gráficos: "graficos" en config.json. Lo que falte sale como siempre.
    static readonly string[] Designs = { "caja", "linea", "suave", "claro" }, Corners = { "ai", "ad", "bi", "bd" };
    static Dictionary<string, object> Style { get { return Json.Obj(Program.Config, "graficos"); } }
    static string Pick(string k, string none) { string v = Json.Str(Style, k); return v == "" ? none : v; }
    static int Number(Dictionary<string, object> c, string k, int none, int least, int most)
    {
        string v = Json.Str(c, k); int n; if (v == "") return none;
        if (!int.TryParse(v, out n) || n < least || n > most) throw new DeckException("Aspecto de los gráficos: revisa los números");
        return n;
    }
    static bool IsColor(string v) { return System.Text.RegularExpressions.Regex.IsMatch(v, "^#[0-9a-fA-F]{6}\\z"); }
    static bool IsLogo(string v) { return System.Text.RegularExpressions.Regex.IsMatch(v, "^[0-9a-f]{16}\\z"); }
    public static void CheckStyle(Dictionary<string, object> c)
    {
        if (c == null) return;
        string d = Json.Str(c, "diseno"), k = Json.Str(c, "color"), l = Json.Str(c, "logo"), at = Json.Str(c, "logoen");
        if (d != "" && Array.IndexOf(Designs, d) < 0 || k != "" && !IsColor(k) || l != "" && !IsLogo(l) || at != "" && Array.IndexOf(Corners, at) < 0) throw new DeckException("Aspecto de los gráficos: elige otra vez el diseño, el color y el logo");
        Number(c, "logotam", 12, 4, 40); Number(c, "comentario", 12, 0, 600);
    }
    static bool logoOff;
    static string Logo { get { return Pick("logo", ""); } }
    public static bool LogoOn { get { return Logo != "" && !logoOff; } }
    public static string SetLogo(string v)
    {
        if (Logo == "") throw new DeckException("Elige antes tu logo en el editor");
        logoOff = v == "" ? !logoOff : v == "no";
        return logoOff ? "Logo quitado" : Told("Logo en pantalla");
    }
    public static string LogoPicture() { return Logo == "" ? "" : Images.Get(Logo); }

    // Comentario del chat. Si en Twitch se borra o se expulsa a quien lo escribió, se quita también de aquí.
    static string talker = "", said = "", tint = "", talkId = "", talkRoom = "", talkLogin = ""; static int talkN, talks; static DateTime talkUntil = DateTime.MinValue;
    static bool TalkUp { get { return DateTime.UtcNow < talkUntil; } }
    public static string Comment(string room, int n, string id, string login, string who, string text, string colour)
    {
        int secs = Number(Style, "comentario", 12, 0, 600);
        lock (gate) { talkRoom = room; talkN = n; talkId = id; talkLogin = login; talker = who; said = text; tint = colour; talks++; talkUntil = secs == 0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(secs); }
        return Told("Comentario en pantalla");
    }
    public static void Quiet() { lock (gate) talkUntil = DateTime.MinValue; }
    public static int Commenting(string room) { lock (gate) return TalkUp && talkRoom == room ? talkN : 0; }
    // Con id se borró un mensaje; con login, todos los de una persona; sin nada, el chat entero.
    public static void Banned(string room, string id, string login) { lock (gate) if (TalkUp && talkRoom == room && (id != null ? talkId == id : login == null || talkLogin == login)) talkUntil = DateTime.MinValue; }

    // Lo que pide OBS.
    public static Dictionary<string, object> State()
    {
        Interlocked.Exchange(ref looked, DateTime.UtcNow.Ticks);
        string all = Pick("color", "#e0182d"); var game = Score.Shown();
        var more = new Dictionary<string, object>(); Tool.Paint(more);
        lock (gate) return new Dictionary<string, object> { { "mas", more }, { "n", number }, { "on", Up }, { "nombre", name }, { "cargo", role }, { "color", color == "" ? all : color }, { "lado", side }, { "cuenta", count == "" ? -1 : Math.Max(0, (int)(ends - DateTime.UtcNow).TotalMilliseconds) }, { "texto", words },
            { "diseno", Pick("diseno", "caja") }, { "general", all }, { "propio", Pick("color", "") != "" }, { "logo", LogoOn ? Logo : "" }, { "logoen", Pick("logoen", "ad") }, { "logotam", Number(Style, "logotam", 12, 4, 40) },
            { "marcador", game }, { "chat", TalkUp ? talks : 0 }, { "quien", TalkUp ? talker : "" }, { "dice", TalkUp ? said : "" }, { "tinte", tint } };
    }
    // Clave al azar de este PC. No sale del PIN: la dirección queda escrita en OBS.
    static string secret;
    static string Secret
    {
        get
        {
            lock (gate)
            {
                if (secret != null) return secret;
                string f = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "graficos.txt"), s = File.Exists(f) ? File.ReadAllText(f).Trim() : "";
                if (!System.Text.RegularExpressions.Regex.IsMatch(s, "^[0-9a-f]{32}\\z")) { var b = new byte[16]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b); s = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); File.WriteAllText(f, s); }
                return secret = s;
            }
        }
    }
    public static string Url { get { return "/grafico/" + Secret; } }
    // Desde otro equipo, la dirección lleva una clave que solo sirve para ver esto.
    public static bool Mine(string path, bool local) { if (local && path.StartsWith("/grafico") && !path.StartsWith(Url)) path = Url + path.Substring(8); return path == Url || path == Url + "/estado" || path == Url + "/logo" || path.StartsWith(Url + "/logo/") && Sponsors.Has(path.Substring(Url.Length + 6)); }

    public const string Page = @"<!DOCTYPE html><html lang='es'><head><meta charset='utf-8'><title>MiDeck gráficos</title><style>
html,body{margin:0;height:100%;overflow:hidden;background:transparent;font-family:'Segoe UI',Arial,sans-serif}
#r{position:absolute;bottom:9vh;left:5vw;max-width:70vw;overflow:hidden;opacity:0;transform:translateX(-4vw);transition:opacity .35s,transform .45s cubic-bezier(.2,.8,.2,1)}
#r.der{left:auto;right:5vw;transform:translateX(4vw)}#r.on{opacity:1;transform:none}
#n{padding:1.1vh 2vw 1.3vh;font-size:5.2vh;line-height:6.4vh;font-weight:700;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
#c{padding:.9vh 2vw 1.2vh;background:rgba(12,14,18,.92);color:#fff;font-size:3.2vh;line-height:4.2vh;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}#c:empty{display:none}
#q{position:absolute;left:0;right:0;top:50%;transform:translateY(-50%);text-align:center;color:#fff;opacity:0;transition:opacity .4s;text-shadow:0 .4vh 2vh rgba(0,0,0,.75)}#q.on{opacity:1}
#t{font-size:6vh;line-height:8vh;font-weight:600}#k{font-size:26vh;line-height:28vh;font-weight:700;font-variant-numeric:tabular-nums}
#r,#m{--c:#e0182d;--i:#fff}
#n{background:var(--c);color:var(--i)}
#m{position:absolute;left:5vw;bottom:9vh;max-width:62vw;overflow:hidden;opacity:0;transform:translateY(4vh);transition:opacity .35s,transform .45s cubic-bezier(.2,.8,.2,1),bottom .35s}#m.on{opacity:1;transform:none}#m.up{bottom:30vh}
#w{padding:.8vh 2vw 1vh;background:var(--c);color:var(--i);font-size:3.4vh;line-height:4.4vh;font-weight:700;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}#w:empty{display:none}
#x{padding:1.2vh 2vw 1.5vh;background:rgba(12,14,18,.92);color:#fff}#x span{display:-webkit-box;-webkit-box-orient:vertical;-webkit-line-clamp:4;overflow:hidden;font-size:4vh;line-height:5.2vh;overflow-wrap:anywhere}
.linea #r,.linea #m{border-left:.9vh solid var(--c);background:rgba(12,14,18,.88)}.linea #n,.linea #c,.linea #w,.linea #x{background:none;color:#fff}.linea #n{padding-bottom:.2vh}.linea #c,.linea #x{padding-top:.2vh}
.suave #r,.suave #m{border-radius:2.4vh}
.claro #r,.claro #m{background:#fff;border-bottom:.9vh solid var(--c)}.claro #n,.claro #c,.claro #w,.claro #x{background:none;color:#15171c}.claro #c{color:#4a4f59}.claro #n{padding-bottom:.2vh}.claro #c,.claro #x{padding-top:.2vh}
.propio #t{display:inline-block;padding:0 3vw;background:var(--c);color:var(--i);text-shadow:none}
#s{position:absolute;top:5vh;left:4vw;display:flex;align-items:stretch;height:6.4vh;line-height:6.4vh;font-size:3.5vh;font-weight:700;color:#fff;background:rgba(12,14,18,.92);overflow:hidden;opacity:0;transform:translateY(-3vh);transition:opacity .35s,transform .45s cubic-bezier(.2,.8,.2,1);white-space:nowrap;font-variant-numeric:tabular-nums}
#s.on{opacity:1;transform:none}#s.ad{left:auto;right:4vw}#s.ac,#s.bc{left:50%;transform:translate(-50%,-3vh)}#s.bc{top:auto;bottom:5vh;transform:translate(-50%,3vh)}#s.ac.on,#s.bc.on{transform:translate(-50%,0)}
#s div{padding:0 1.6vh}#s i{width:1.1vh}#s .t{max-width:24vw;overflow:hidden;text-overflow:ellipsis}#s .p{min-width:4vh;text-align:center;font-size:4.4vh;background:rgba(255,255,255,.14)}#s .p+.p{border-left:.3vh solid rgba(255,255,255,.35)}#s .hit{animation:hit 1.6s}@keyframes hit{0%,60%{background:#fff;color:#000}}
#sk{min-width:11vh;text-align:center;font-weight:600}#sr{padding-left:0!important;font-weight:600;opacity:.8}#sk:empty,#sr:empty{display:none}#sk:empty+#sr{padding-left:1.6vh!important}
.suave #s{border-radius:1.6vh}.claro #s{background:#fff;color:#15171c}.claro #s .p{background:rgba(0,0,0,.08)}.claro #s .p+.p{border-color:rgba(0,0,0,.2)}
#l,#pz{position:absolute;display:none;max-width:40vw}#l.on,#pz.on{display:block}#pz{animation:ver .6s}@keyframes ver{from{opacity:0}}
#z{position:absolute;left:0;right:0;bottom:0;height:6.4vh;line-height:6.2vh;overflow:hidden;background:rgba(12,14,18,.94);border-top:.4vh solid var(--c);color:#fff;font-size:3.6vh;font-weight:600;white-space:nowrap;transform:translateY(7vh);transition:transform .45s}#z.on{transform:none}#z span{position:absolute;left:0;top:0;padding-left:100vw;will-change:transform}
.claro #z{background:#fff;color:#15171c}
#o{position:absolute;right:4vw;top:50%;width:32vw;transform:translateY(-50%)}#o>div{display:none;margin:2vh 0;padding:2vh 1.6vw;border-top:.9vh solid var(--c);background:rgba(12,14,18,.92);color:#fff;animation:ver .5s}#o>div.on{display:block}.suave #o>div{border-radius:1.6vh}.claro #o>div{background:#fff;color:#15171c}
#vq{font-size:3.6vh;line-height:4.6vh;font-weight:700;overflow-wrap:anywhere}.vo{margin-top:1.4vh;font-size:3vh;line-height:4vh}.vo b{float:right;margin-left:1vw;font-variant-numeric:tabular-nums}.vo i{display:block;clear:both;height:1.6vh;background:rgba(128,128,128,.35)}.vo i u{display:block;height:100%;width:0;background:var(--c);transition:width .5s}.vo.top{font-weight:700}#vn{margin-top:1.4vh;font-size:2.4vh;opacity:.8}
#g{text-align:center}#gt{font-size:3.2vh;line-height:4.2vh;font-weight:600}#gn{font-size:7vh;line-height:9vh;font-weight:700;overflow-wrap:anywhere}#gn.hit{animation:sale .7s cubic-bezier(.2,1.4,.4,1)}@keyframes sale{from{transform:scale(.3);opacity:0}}#gs{font-size:2.6vh;opacity:.85}
#u{text-align:center}#u img{width:24vh;height:24vh;image-rendering:pixelated;background:#fff}#ut{margin-top:1vh;font-size:3vh;line-height:4vh;font-weight:600}
.conz #r,.conz #m{bottom:11vh}.conz #m.up{bottom:32vh}.conz #s.bi,.conz #s.bd,.conz #s.bc{bottom:9vh}
</style></head><body><img id='l' alt=''><img id='pz' alt=''><div id='o'><div id='v'><div id='vq'></div><div id='vo'></div><div id='vn'></div></div><div id='g'><div id='gt'></div><div id='gn'></div><div id='gs'></div></div><div id='u'><img id='ui' alt=''><div id='ut'></div></div></div><div id='z'><span></span></div><div id='s'><i id='sca'></i><div class='t' id='sa'></div><div class='p' id='spa'></div><div class='p' id='spb'></div><div class='t' id='sb'></div><i id='scb'></i><div id='sk'></div><div id='sr'></div></div><div id='m'><div id='w'></div><div id='x'><span id='xt'></span></div></div><div id='r'><div id='n'></div><div id='c'></div></div><div id='q'><div id='t'></div><div id='k'></div></div><script>
const $=i=>document.getElementById(i),base=location.pathname.replace(/\/$/,'');let end=0,shown=-1,hide=0,bad=0,talk=0,wait=0,logo='';
function ink(c){const v=[1,3,5].map(i=>parseInt(c.substr(i,2),16));return v[0]*.299+v[1]*.587+v[2]*.114>165?'#000':'#fff'}
function tone(e,c){e.style.setProperty('--c',c);e.style.setProperty('--i',ink(c))}
function put(d){$('n').textContent=d.nombre;$('c').textContent=d.cargo;tone($('r'),d.color);$('r').className=d.lado==='der'?'der':'';void $('r').offsetWidth;$('r').classList.add('on')}
function speak(d){$('w').textContent=d.quien;$('xt').textContent=d.dice;tone($('m'),d.general);void $('m').offsetWidth;$('m').classList.add('on')}
async function mark(n){logo=n;if(!n){$('l').className='';return}try{const p=(await(await fetch(base+'/logo',{cache:'no-store'})).json()).png;if(logo!==n)return;if(p){$('l').src=p;$('l').className='on'}else $('l').className=''}catch(e){if(logo===n)logo=''}}
function draw(d){
 const x=d.mas||{};board(d.marcador);document.body.className=(d.diseno||'')+(d.propio?' propio':'')+(x.cinta?' conz':'');extra(x,d);if(d.general)tone($('q'),d.general);
 if(!d.on){if(shown!==-1)clearTimeout(hide);$('r').classList.remove('on');shown=-1}
 else if(d.n!==shown){const was=$('r').classList.contains('on');shown=d.n;$('r').classList.remove('on');clearTimeout(hide);hide=setTimeout(()=>put(d),was?380:0)}
 $('m').classList.toggle('up',!!d.on&&d.lado!=='der');
 if(!d.chat){if(talk)clearTimeout(wait);$('m').classList.remove('on');talk=0}
 else if(d.chat!==talk){const was=$('m').classList.contains('on');talk=d.chat;$('m').classList.remove('on');clearTimeout(wait);wait=setTimeout(()=>speak(d),was?380:0)}
 if((d.logo||'')!==logo)mark(d.logo||'');
 if(logo){const s=$('l').style,a=d.logoen||'ad';s.height=d.logotam+'vh';s.top=a[0]==='a'?'5vh':'auto';s.bottom=a[0]==='b'?(x.cinta?'9vh':'5vh'):'auto';s.left=a[1]==='i'?'4vw':'auto';s.right=a[1]==='d'?'4vw':'auto'}
 if(d.cuenta<0){$('q').classList.remove('on');end=0}else{end=performance.now()+d.cuenta;$('t').textContent=d.texto;$('q').classList.add('on')}
}
let zn=-1,pn='',gv=-1;
const say=(i,t)=>{if($(i).textContent!==t)$(i).textContent=t};
function roll(c){
 const z=$('z'),e=z.firstChild;if(!c){z.classList.remove('on');zn=-1;return}
 z.classList.add('on');if(c.n+'.'+c.v===zn)return;zn=c.n+'.'+c.v;e.textContent=c.t.join('     •     ');e.getAnimations().forEach(a=>a.cancel());
 const w=e.offsetWidth;e.animate([{transform:'translateX(0)'},{transform:'translateX('+-w+'px)'}],{duration:w/(innerWidth*[.05,.09,.14][c.v-1])*1000,iterations:Infinity})}
async function sponsor(p,d,c){
 const e=$('pz');if(!p){e.className='';pn='';return}
 const s=e.style,a=p.en,same=logo&&a===(d.logoen||'ad')?d.logotam+2:0;s.height=p.tam+'vh';s.top=a[0]==='a'?5+same+'vh':'auto';s.bottom=a[0]==='b'?(c?9:5)+same+'vh':'auto';s.left=a[1]==='i'?'4vw':'auto';s.right=a[1]==='d'?'4vw':'auto';
 if(p.id===pn)return;pn=p.id;try{const g=(await(await fetch(base+'/logo/'+p.id,{cache:'force-cache'})).json()).png;if(pn!==p.id)return;e.className='';void e.offsetWidth;e.src=g;e.className=g?'on':''}catch(x){if(pn===p.id)pn=''}}
function extra(x,d){
 for(const i of ['o','z'])if(d.general)tone($(i),d.general);roll(x.cinta);sponsor(x.patro,d,x.cinta);
 const left=x.patro&&x.patro.en[1]==='d'||logo&&(d.logoen||'ad')==='ad',box=$('o').style;box.left=left?'4vw':'auto';box.right=left?'auto':'4vw'; // enfrente de los logos, para no taparlos
 const v=x.voto,g=x.sorteo,q=x.qr;$('v').className=v?'on':'';$('g').className=g?'on':'';$('u').className=q?'on':'';
 if(v){say('vq',v.q);say('vn',(v.abierta?'Vota en el chat con el número. ':'Votación cerrada. ')+v.n+(v.n===1?' voto':' votos'));const b=$('vo');while(b.children.length>v.ops.length)b.lastChild.remove();
  while(b.children.length<v.ops.length){const r=document.createElement('div');r.innerHTML='<span></span><b></b><i><u></u></i>';b.append(r)}
  const top=Math.max(...v.ops.map(o=>o[1]));v.ops.forEach((o,i)=>{const r=b.children[i],t=i+1+'. '+o[0];r.className=!v.abierta&&v.n&&o[1]===top?'vo top':'vo';if(r.children[0].textContent!==t)r.children[0].textContent=t;r.children[1].textContent=o[1]+' %';r.querySelector('u').style.width=o[1]+'%'})}
 if(g){say('gt',g.gana?'Ha salido':'Sorteo');say('gn',g.gana||g.palabra);say('gs',g.gana?'':g.abierto?'Escríbelo en el chat para participar. '+g.n+(g.n===1?' persona':' personas'):g.n+(g.n===1?' persona':' personas'));if(g.vez!==gv){gv=g.vez;$('gn').className='';if(g.gana){void $('gn').offsetWidth;$('gn').className='hit'}}}
 if(q){if($('ui').src!==q.png)$('ui').src=q.png;say('ut',q.texto)}}
let sm=null,sat=0;
function hit(e,v){v=String(v);if(e.textContent===v)return;const up=e.textContent!==''&&+v>+e.textContent;e.textContent=v;e.classList.remove('hit');if(up){void e.offsetWidth;e.classList.add('hit')}}
function board(m){
 if(!m){sm=null;$('s').classList.remove('on');return}
 const was=$('s').classList.contains('on');sm=m;sat=performance.now();$('s').className=m.sitio+(was?' on':'');if(!was){$('spa').textContent=$('spb').textContent='';void $('s').offsetWidth;$('s').classList.add('on')}
 $('sa').textContent=m.a;$('sb').textContent=m.b;$('sca').style.background=m.ca;$('scb').style.background=m.cb;hit($('spa'),m.pa);hit($('spb'),m.pb);$('sr').textContent=m.parte;tick()}
function tick(){if(!sm)return;if(sm.ms<0){$('sk').textContent='';return}const t=sm.ms+(sm.corre?(performance.now()-sat)*(sm.baja?-1:1):0),s=Math.max(0,sm.baja?Math.ceil(t/1000):Math.floor(t/1000));const x=Math.floor(s/60)+':'+String(s%60).padStart(2,'0');if($('sk').textContent!==x)$('sk').textContent=x}
function clock(){tick();if(!end)return;const s=Math.max(0,Math.ceil((end-performance.now())/1000)),h=Math.floor(s/3600),m=Math.floor(s%3600/60),z=String(s%60).padStart(2,'0');$('k').textContent=(h?h+':'+String(m).padStart(2,'0'):m)+':'+z}
async function ask(){try{draw(await(await fetch(base+'/estado',{cache:'no-store'})).json());bad=0;clock()}catch(e){if(++bad>12)draw({on:false,cuenta:-1,logo:logo})}setTimeout(ask,250)}
ask();setInterval(clock,100)
</script></body></html>";
}

// Informe de cada directo o grabación: cuánto duró, si se cortó, qué escenas se usaron y qué momentos se marcaron.
static class Report
{
    class Trip { public DateTime Began; public double Live = -1, Rec = -1; public long Lost, Total; public int Changes; public string Score = "";
        public List<KeyValuePair<string, double>> Scenes = new List<KeyValuePair<string, double>>(); public List<string> Bad = new List<string>(); }
    static readonly object gate = new object();
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "informes.json");
    static List<Dictionary<string, object>> all; static Trip now; static string scene = ""; static DateTime seen, saved; static bool slow, link;

    static List<Dictionary<string, object>> All()
    {
        if (all != null) return all;
        all = new List<Dictionary<string, object>>();
        try { if (File.Exists(FileName)) all.AddRange(Program.Items(Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)), "informes")); }
        catch (Exception) { Program.Log("informes.json no se puede leer: los informes empiezan de cero."); }
        return all;
    }
    static string Clock(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(s))); return ((int)t.TotalHours) + t.ToString("\\:mm\\:ss"); }
    static string Words(double s) { int m = (int)(s / 60), h = m / 60; return s < 60 ? (int)s + " s" : h == 0 ? m + " min" : h + " h " + m % 60 + " min"; }

    static void Count()
    {
        var t = DateTime.UtcNow; double s = (t - seen).TotalSeconds; seen = t;
        if (scene == "" || s <= 0 || s > 60) return;
        int i = now.Scenes.FindIndex(x => x.Key == scene);
        if (i < 0) { if (now.Scenes.Count < 60) now.Scenes.Add(new KeyValuePair<string, double>(scene, s)); }
        else now.Scenes[i] = new KeyValuePair<string, double>(scene, now.Scenes[i].Value + s);
    }
    static void Trouble(string text) { if (now.Bad.Count < 40) now.Bad.Add(Clock((DateTime.UtcNow - now.Began).TotalSeconds) + "  " + text); }

    // En cada lectura de OBS. "rec" y "live" son los segundos que lleva cada cosa, o -1.
    public static void Step(double rec, double live, string s, long lost, long total, bool dropping, bool again)
    {
        lock (gate)
        {
            if (rec < 0 && live < 0) { if (now != null) End(); scene = s; return; }
            if (now == null)
            {
                now = new Trip { Began = DateTime.UtcNow.AddSeconds(-Math.Max(rec, live)) }; seen = saved = DateTime.UtcNow; slow = link = false; scene = s;
                // Si MiDeck se cerró a medias, sigue con el informe que ya tenía.
                var last = All().Count > 0 ? All()[0] : null; long ticks;
                if (last != null && Json.Str(last, "abierto") == "True" && long.TryParse(Json.Str(last, "empezo"), out ticks) && Math.Abs((new DateTime(ticks, DateTimeKind.Utc) - now.Began).TotalSeconds) < 20) { Restore(last, ticks); All().RemoveAt(0); }
            }
            Look(s); Count();
            now.Rec = Math.Max(now.Rec, rec); now.Live = Math.Max(now.Live, live);
            if (live >= 0) { now.Lost = lost; now.Total = total; }
            if (dropping && !slow) Trouble("La conexión empezó a perder imágenes"); slow = dropping;
            if (again && !link) Trouble("OBS perdió la conexión con la plataforma y la reintentó"); link = again;
            if ((DateTime.UtcNow - saved).TotalSeconds > 30) { saved = DateTime.UtcNow; Write(true); }
        }
    }
    static void Restore(Dictionary<string, object> d, long ticks)
    {
        now.Began = new DateTime(ticks, DateTimeKind.Utc); now.Changes = int.Parse(Json.Str(d, "cambios")); now.Live = double.Parse(Json.Str(d, "directo")); now.Rec = double.Parse(Json.Str(d, "grabacion"));
        foreach (var x in Program.Items(d, "escenas")) now.Scenes.Add(new KeyValuePair<string, double>(Json.Str(x, "nombre"), double.Parse(Json.Str(x, "s"))));
        foreach (string b in Json.Str(d, "avisos").Split('\n')) if (b != "") now.Bad.Add(b);
    }
    static void Look(string s) { if (s == "" || s == scene) return; Count(); if (scene != "") now.Changes++; scene = s; }
    public static void Scene(string s) { lock (gate) if (now != null) Look(s); }
    public static void Missing() { lock (gate) if (now != null) { if (scene != "") { Trouble("MiDeck perdió la conexión con OBS"); Count(); scene = ""; } } }
    public static void Final(string score) { lock (gate) if (now != null) now.Score = score; }

    static Dictionary<string, object> Write(bool open)
    {
        var d = new Dictionary<string, object> { { "empezo", now.Began.Ticks.ToString() }, { "acabo", DateTime.UtcNow.Ticks.ToString() }, { "abierto", open }, { "directo", (long)now.Live }, { "grabacion", (long)now.Rec }, { "perdidos", now.Lost }, { "total", now.Total }, { "cambios", now.Changes },
            { "marcador", now.Score }, { "avisos", string.Join("\n", now.Bad.ToArray()) }, { "escenas", now.Scenes.ConvertAll(x => (object)new Dictionary<string, object> { { "nombre", x.Key }, { "s", (long)Math.Round(x.Value) } }) } };
        var list = new List<object> { d }; foreach (var x in All()) if (list.Count < 30) list.Add(x);
        try
        {
            string tmp = FileName + ".tmp"; File.WriteAllText(tmp, Json.Write(new Dictionary<string, object> { { "informes", list } }), new UTF8Encoding(false));
            if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
        }
        catch (Exception e) { Program.Log("No se pudo guardar el informe: " + e.Message); }
        return d;
    }
    static void End()
    {
        Count(); var d = Write(false); var t = now; now = null;
        All().Insert(0, Json.Parse(Json.Write(d))); if (all.Count > 30) all.RemoveAt(30);
        Macros.Tell((t.Live >= 0 ? "Directo terminado: " + Words(t.Live) : "Grabación terminada: " + Words(t.Rec)) + ". El informe está en el editor.");
    }
    public static void Stop() { lock (gate) if (now != null) End(); }

    // Para el editor, primero lo más reciente.
    public static List<object> List()
    {
        lock (gate)
        {
            var res = new List<object>();
            foreach (var d in All())
            {
                long ticks, lost, total; double live, rec; if (!long.TryParse(Json.Str(d, "empezo"), out ticks)) continue;
                var began = new DateTime(ticks, DateTimeKind.Utc); double.TryParse(Json.Str(d, "directo"), out live); double.TryParse(Json.Str(d, "grabacion"), out rec); long.TryParse(Json.Str(d, "perdidos"), out lost); long.TryParse(Json.Str(d, "total"), out total);
                var scenes = new List<object>();
                foreach (var x in Program.Items(d, "escenas")) scenes.Add(new Dictionary<string, object> { { "nombre", Json.Str(x, "nombre") }, { "s", long.Parse(Json.Str(x, "s")) } });
                var marks = new List<object>(); foreach (var m in Chapters.Of(live >= 0 ? "directo" : "grabacion", began, new DateTime(long.Parse(Json.Str(d, "acabo")), DateTimeKind.Utc))) marks.Add(Clock(m.At) + "  " + m.Name);
                res.Add(new Dictionary<string, object> { { "titulo", (live >= 0 ? "Directo" : "Grabación") + " del " + began.ToLocalTime().ToString("dd/MM/yyyy, HH:mm") }, { "directo", live >= 0 ? Clock(live) : "" }, { "grabacion", rec >= 0 ? Clock(rec) : "" },
                    { "perdidos", total > 0 && live >= 0 ? (object)Math.Round(lost * 100.0 / total, 2) : null }, { "cambios", Json.Str(d, "cambios") }, { "marcador", Json.Str(d, "marcador") }, { "avisos", new List<object>(Array.ConvertAll(Json.Str(d, "avisos").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries), x => (object)x)) }, { "escenas", scenes }, { "momentos", marks } });
            }
            return res;
        }
    }
}

// Marcador de un partido. Valor: "reloj\nminutos\npasos\nsitio\npartes\nlocal\ncolor\nvisitante\ncolor". Lo que pasa en el partido se guarda en marcador.json.
static class Score
{
    class Set { public string Mode, Spot, A, B, CA, CB; public int Min; public bool Many; public string[] Parts; }
    class Game { public string A, B; public int PA, PB, Part; public double Base; public DateTime Since = DateTime.MinValue; public bool On; }
    static readonly object gate = new object();
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "marcador.json");
    static readonly Dictionary<string, Game> games = new Dictionary<string, Game>(); static bool loaded;

    static Set Read(string v)
    {
        var p = v.Split('\n'); int m = 0;
        Func<string, bool> color = c => System.Text.RegularExpressions.Regex.IsMatch(c, "^#[0-9a-fA-F]{6}\\z");
        if (p.Length != 9 || Array.IndexOf(new[] { "sube", "baja", "sin" }, p[0]) < 0 || !int.TryParse(p[1], out m) || m < 0 || m > 90 || p[2] != "1" && p[2] != "3" || Array.IndexOf(new[] { "ai", "ac", "ad", "bc" }, p[3]) < 0 || !color(p[6]) || !color(p[8])) throw new DeckException("el marcador no es válido: vuelve a elegir la acción");
        if (p[0] == "baja" && m == 0) throw new DeckException("si el reloj del marcador baja, cada parte necesita minutos");
        foreach (string n in new[] { p[5], p[7] }) CheckName(n);
        var parts = p[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 12 || Array.Exists(parts, x => x.Trim().Length > 10)) throw new DeckException("el marcador puede tener 12 partes de 10 letras como mucho");
        return new Set { Mode = p[0], Min = m, Many = p[2] == "3", Spot = p[3], Parts = parts.Length == 0 ? new[] { "" } : Array.ConvertAll(parts, x => x.Trim()), A = p[5].Trim(), CA = p[6], B = p[7].Trim(), CB = p[8] };
    }
    static void CheckName(string n) { if (n.Trim() == "" || n.Length > 20) throw new DeckException("cada equipo necesita un nombre de 20 letras como mucho"); }
    public static void Check(string v) { Read(v); }

    static Dictionary<string, object> Button(string key)
    {
        foreach (var b in Program.Buttons()) foreach (var x in new[] { b, Program.Hold(b) }) if (x != null && Json.Str(x, "tipo") == "marcador" && Rundown.Key(x) == key) return x;
        return null;
    }
    static Set Find(string key) { var b = Button(key); if (b == null) throw new DeckException("Ese marcador ha cambiado en el PC. Ciérralo y ábrelo otra vez"); return Read(Json.Str(b, "valor")); }
    static double Start(Set s, int part) { return s.Mode == "sube" ? s.Min * 60.0 * part : s.Mode == "baja" ? s.Min * 60.0 : 0; }
    static Game Of(string key, Set s)
    {
        Load(); Game g;
        if (!games.TryGetValue(key, out g)) games[key] = g = new Game { A = s.A, B = s.B, Base = Start(s, 0) };
        if (g.Part >= s.Parts.Length) g.Part = s.Parts.Length - 1;
        return g;
    }
    static double Time(Set s, Game g)
    {
        double run = g.Since == DateTime.MinValue ? 0 : (DateTime.UtcNow - g.Since).TotalSeconds;
        return Math.Max(0, Math.Min(35999, s.Mode == "baja" ? g.Base - run : g.Base + run));
    }
    static bool Runs(Set s, Game g) { return g.Since != DateTime.MinValue && (s.Mode != "baja" || Time(s, g) > 0); }

    static void Load()
    {
        if (loaded) return; loaded = true;
        try
        {
            if (!File.Exists(FileName)) return;
            foreach (var o in Program.Items(Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)), "partidos"))
            {
                long since = long.Parse(Json.Str(o, "desde"));
                games[Json.Str(o, "clave")] = new Game { A = Json.Str(o, "a"), B = Json.Str(o, "b"), PA = int.Parse(Json.Str(o, "pa")), PB = int.Parse(Json.Str(o, "pb")), Part = int.Parse(Json.Str(o, "parte")), Base = long.Parse(Json.Str(o, "ms")) / 1000.0, Since = since == 0 ? DateTime.MinValue : new DateTime(since, DateTimeKind.Utc), On = Json.Str(o, "visto") == "True" };
            }
        }
        catch (Exception) { games.Clear(); Program.Log("marcador.json no se puede leer: el marcador empieza de cero."); }
    }
    static void Save()
    {
        var gone = new List<string>(); foreach (string k in games.Keys) if (Button(k) == null) gone.Add(k); foreach (string k in gone) games.Remove(k);
        var list = new List<object>();
        foreach (var x in games) { var g = x.Value; list.Add(new Dictionary<string, object> { { "clave", x.Key }, { "a", g.A }, { "b", g.B }, { "pa", g.PA }, { "pb", g.PB }, { "parte", g.Part }, { "ms", (long)(g.Base * 1000) }, { "desde", g.Since == DateTime.MinValue ? "0" : g.Since.Ticks.ToString() }, { "visto", g.On } }); }
        try
        {
            string tmp = FileName + ".tmp"; File.WriteAllText(tmp, Json.Write(new Dictionary<string, object> { { "partidos", list } }), new UTF8Encoding(false));
            if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
        }
        catch (Exception e) { Program.Log("No se pudo guardar el marcador: " + e.Message); }
    }

    static Dictionary<string, object> Pack(Set s, Game g)
    {
        return new Dictionary<string, object> { { "a", g.A }, { "b", g.B }, { "ca", s.CA }, { "cb", s.CB }, { "pa", g.PA }, { "pb", g.PB }, { "parte", s.Parts[g.Part] }, { "ms", s.Mode == "sin" ? -1 : (long)(Time(s, g) * 1000) }, { "corre", Runs(s, g) }, { "baja", s.Mode == "baja" }, { "sitio", s.Spot } };
    }
    public static Dictionary<string, object> State(string key)
    {
        var s = Find(key);
        lock (gate) { var g = Of(key, s); var d = Pack(s, g); d["varios"] = s.Many; d["partes"] = s.Parts.Length; d["en"] = g.Part; d["on"] = g.On; d["visto"] = Graphic.Seen; return d; }
    }
    // Lo que ve OBS, o null.
    public static Dictionary<string, object> Shown()
    {
        lock (gate)
        {
            Load();
            foreach (var x in games) if (x.Value.On) { var b = Button(x.Key); if (b == null) continue; try { return Pack(Read(Json.Str(b, "valor")), x.Value); } catch (DeckException) { } }
            return null;
        }
    }
    public static bool On(Dictionary<string, object> b) { lock (gate) { Load(); Game g; return games.Count > 0 && games.TryGetValue(Rundown.Key(b), out g) && g.On; } }

    public static void Do(string key, Dictionary<string, object> q)
    {
        var s = Find(key); string op = Json.Str(q, "que"); int n; int.TryParse(Json.Str(q, "n"), out n); string score = null;
        lock (gate)
        {
            var g = Of(key, s); double t = Time(s, g); bool runs = Runs(s, g);
            if (op == "punto")
            {
                string side = Json.Str(q, "lado"); if (side != "a" && side != "b" || n == 0 || Math.Abs(n) > 3) throw new DeckException("No se entiende el tanto");
                if (side == "a") g.PA = Math.Max(0, Math.Min(999, g.PA + n)); else g.PB = Math.Max(0, Math.Min(999, g.PB + n));
            }
            else if (op == "reloj" && s.Mode != "sin") { bool go = Json.Str(q, "si") == "True"; if (go != runs) { if (go && s.Mode == "baja" && t <= 0) throw new DeckException("El reloj está a cero. Pasa de parte o suma tiempo"); g.Base = t; g.Since = go ? DateTime.UtcNow : DateTime.MinValue; } }
            else if (op == "mueve" && s.Mode != "sin" && Math.Abs(n) <= 600) { g.Base = Math.Max(0, Math.Min(35999, t + n)); g.Since = runs ? DateTime.UtcNow : DateTime.MinValue; }
            else if (op == "parte") { if (n < 0 || n >= s.Parts.Length) throw new DeckException("Esa parte no existe"); if (n != g.Part) { g.Part = n; g.Base = Start(s, n); g.Since = DateTime.MinValue; } }
            else if (op == "ver") { bool on = Json.Str(q, "si") == "True"; foreach (var x in games.Values) x.On = false; g.On = on; }
            else if (op == "nombres") { string a = Json.Str(q, "a").Replace("\n", " ").Trim(), b = Json.Str(q, "b").Replace("\n", " ").Trim(); CheckName(a); CheckName(b); g.A = a; g.B = b; }
            else if (op == "cero") { g.PA = g.PB = g.Part = 0; g.Base = Start(s, 0); g.Since = DateTime.MinValue; }
            else throw new DeckException("Orden desconocida");
            Save(); if (g.On && op != "cero") score = g.A + " " + g.PA + " - " + g.PB + " " + g.B;
        }
        if (score != null) Report.Final(score);
    }
}

// Diagnóstico: qué falla en este PC y cómo se arregla. Solo mira; no cambia nada.
static class Health
{
    static readonly object gate = new object();
    static DateTime netAt; static bool netOn = true, netPublic;

    static object Call(object o, string name, System.Reflection.BindingFlags how, params object[] args) { return o.GetType().InvokeMember(name, how, null, o, args); }
    const System.Reflection.BindingFlags Read = System.Reflection.BindingFlags.GetProperty, Do = System.Reflection.BindingFlags.InvokeMethod;

    // Lo que Windows ya sabe de la red, sin conectarse a ningún sitio.
    public static void Net(out bool online, out bool open)
    {
        lock (gate)
        {
            if (DateTime.UtcNow - netAt > TimeSpan.FromSeconds(8))
            {
                netAt = DateTime.UtcNow; netOn = true; netPublic = false;
                try
                {
                    object m = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
                    netOn = (bool)Call(m, "IsConnectedToInternet", Read);
                    foreach (object n in (System.Collections.IEnumerable)Call(m, "GetNetworks", Do, 1)) if (Convert.ToInt32(Call(n, "GetCategory", Do)) == 0) netPublic = true;
                }
                catch (Exception) { }
            }
            online = netOn; open = netPublic;
        }
    }

    // 1: lo permite; 0: no hay regla; -1: lo bloquea; 2: no se sabe.
    static int Wall()
    {
        try
        {
            object p = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
            int now = Convert.ToInt32(Call(p, "CurrentProfileTypes", Read)), res = 0; bool any = false;
            foreach (int k in new[] { 1, 2, 4 }) if ((now & k) != 0 && (bool)Call(p, "FirewallEnabled", Read, k)) any = true;
            if (!any) return 1;
            string me = WF.Application.ExecutablePath;
            foreach (object r in (System.Collections.IEnumerable)Call(p, "Rules", Read))
            {
                string app = Call(r, "ApplicationName", Read) as string;
                if (string.IsNullOrEmpty(app) || !string.Equals(Environment.ExpandEnvironmentVariables(app), me, StringComparison.OrdinalIgnoreCase)) continue;
                if (!(bool)Call(r, "Enabled", Read) || Convert.ToInt32(Call(r, "Direction", Read)) != 1 || (Convert.ToInt32(Call(r, "Profiles", Read)) & now) == 0) continue;
                int kind = Convert.ToInt32(Call(r, "Protocol", Read)); if (kind != 6 && kind != 256) continue;
                if (Convert.ToInt32(Call(r, "Action", Read)) == 0) return -1;
                res = 1;
            }
            return res;
        }
        catch (Exception) { return 2; }
    }

    public static bool Restart()
    {
        try { using (var k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired")) return k != null; }
        catch (Exception) { return false; }
    }

    static bool Uses(string type) { return Program.Buttons().Exists(b => Json.Str(b, "tipo") == type || Json.Str(Program.Hold(b), "tipo") == type); }

    // Botones que abren un archivo o programa que ya no está.
    static List<string> Broken()
    {
        var res = new List<string>();
        foreach (var b in Program.Buttons())
            foreach (var a in new[] { b, Program.Hold(b) })
            {
                string v = Json.Str(a, "tipo") == "abrir" ? Environment.ExpandEnvironmentVariables(Json.Str(a, "valor")).Trim().Trim('"') : "", t = Json.Str(b, "texto");
                if (v.Length < 3 || v[1] != ':' || v[2] != '\\') continue;
                try { if (new DriveInfo(v.Substring(0, 1)).DriveType == DriveType.Network) continue; } catch (Exception) { }
                if (!File.Exists(v) && !Directory.Exists(v) && !res.Contains(t)) res.Add(t);
            }
        return res;
    }

    static string Few(List<string> l) { return "«" + string.Join("», «", l.GetRange(0, Math.Min(5, l.Count)).ToArray()) + "»" + (l.Count > 5 ? " y " + (l.Count - 5) + " más" : ""); }

    public static List<object> Rows()
    {
        var rows = new List<object>();
        Action<string, string, string, string> row = (name, state, text, fix) => rows.Add(new Dictionary<string, object> { { "nombre", name }, { "estado", state }, { "texto", text }, { "arreglo", fix } });
        int live = Phones.Live().Count, known = Phones.All().Count;
        if (live > 0) row("Teléfonos", "bien", live == 1 ? "1 conectado ahora." : live + " conectados ahora.", "");
        else row("Teléfonos", "ojo", known == 0 ? "Todavía no hay ninguno autorizado." : "Ninguno conectado ahora.", known == 0 ? "Escanea con el teléfono el código QR de la ventana de MiDeck." : "Abre MiDeck en el teléfono. Tiene que estar en la misma red wifi que este PC.");

        bool online, open; Net(out online, out open);
        int wall = Wall();
        if (wall == -1) row("Firewall de Windows", "mal", "Bloquea MiDeck: los teléfonos no pueden entrar.", "En Seguridad de Windows, abre Firewall y protección de red, Permitir una aplicación a través del firewall, y marca MiDeck.");
        else if (wall == 0 && live == 0) row("Firewall de Windows", "ojo", "No hay permiso para MiDeck.", "Si el teléfono no conecta, abre en Seguridad de Windows Firewall y protección de red, Permitir una aplicación a través del firewall, y añade MiDeck.");
        else if (wall == 2) row("Firewall de Windows", "ojo", "No se ha podido consultar.", live > 0 ? "" : "Si el teléfono no conecta, comprueba que el firewall permite MiDeck.");
        else row("Firewall de Windows", "bien", "No impide la conexión.", "");
        if (open && live == 0) row("Red", "ojo", "Windows trata alguna red como pública y puede ocultar este PC a los teléfonos.", "Si es la red de tu casa o estudio, ponla como privada en Configuración, Red e Internet, Propiedades.");
        else row("Red", "bien", open ? "Los teléfonos conectan, aunque Windows trata alguna red como pública." : "Red privada.", "");
        row("Internet", online ? "bien" : "ojo", online ? "Hay conexión." : "Windows dice que no hay conexión.", online ? "" : "MiDeck funciona sin internet, pero no el clima, el chat, YouTube ni las versiones nuevas.");

        bool obsUsed = Uses("obs") || Uses("panelobs") || Uses("revisar") || Json.Str(Json.Obj(Program.Config, "obs"), "clave") != "";
        if (Program.Obs.Connected) row("OBS", "bien", "Conectado.", "");
        else if (Program.Obs.Refused) row("OBS", "mal", "No acepta la contraseña.", "En la ventana de MiDeck, pulsa Conectar OBS y pega la contraseña del servidor WebSocket.");
        else if (obsUsed) { bool on = ObsForm.Running; row("OBS", on ? "mal" : "ojo", on ? "Está abierto, pero no responde a MiDeck." : "No está abierto.", on ? "En OBS, abre Herramientas, Ajustes del servidor WebSocket, y marca «Habilitar servidor WebSocket»." : "Ábrelo cuando lo necesites. MiDeck se conecta solo."); }
        if (Atem.Address != "") row("ATEM", Atem.Connected ? "bien" : "mal", Atem.Connected ? "Conectado: " + Atem.Product + "." : Atem.Status(), Atem.Connected ? "" : "En la ventana de MiDeck, pulsa Conectar ATEM y sigue los pasos.");

        try { bool off = Audio.Muted(true); row("Micrófono", off ? "ojo" : "bien", off ? "Está silenciado en Windows." : "Activado en Windows.", off ? "Si lo necesitas, actívalo con un botón de micrófono o en Configuración, Sistema, Sonido." : ""); }
        catch (DeckException) { if (Uses("microfono") || Uses("intercom")) row("Micrófono", "mal", "Windows no encuentra ninguno.", "Conéctalo y elígelo en Configuración, Sistema, Sonido."); }
        var gone = Broken();
        if (gone.Count > 0) row("Botones", "mal", "Abren algo que ya no está: " + Few(gone) + ".", "Elige cada uno en el editor y corrige qué abre.");
        else row("Botones", "bien", "Lo que abren existe.", "");
        bool pad = Program.Buttons().Exists(b => { object v; return Json.Str(b, "tipo") == "mando" && b.TryGetValue("valor", out v) && Json.Write(v).Contains("modo:xbox"); });
        if (pad && !XPad.Ready) row("Mando de Xbox", "ojo", "Falta su controlador.", "Elige el botón del mando en el editor: explica cómo instalarlo.");
        try { double free = new DriveInfo(Path.GetPathRoot(AppDomain.CurrentDomain.BaseDirectory)).AvailableFreeSpace / 1073741824.0; row("Espacio en el disco", free < 2 ? "mal" : free < 10 ? "ojo" : "bien", "Quedan " + Math.Floor(free) + " GB.", free < 10 ? "Libera espacio en Configuración, Sistema, Almacenamiento." : ""); } catch (Exception) { }
        if (Restart()) row("Windows", "ojo", "Tiene pendiente un reinicio para actualizarse.", "Reinicia antes de un directo.");
        row("Versión", Updates.Found == "" ? "bien" : "ojo", "MiDeck " + Updates.Version + (Updates.Found == "" ? "." : ". Hay una nueva: " + Updates.Found + "."), Updates.Found == "" ? "" : "Instálala desde la ventana de MiDeck.");
        return rows;
    }

    public static Dictionary<string, object> Get()
    {
        var rows = Rows(); var s = new StringBuilder("\r\nDiagnóstico:\r\n");
        foreach (Dictionary<string, object> r in rows) s.Append("[" + Json.Str(r, "estado") + "] " + Json.Str(r, "nombre") + ": " + Json.Str(r, "texto") + "\r\n");
        return new Dictionary<string, object> { { "filas", rows }, { "informe", Diary.Clean(Diary.Report() + s) } };
    }
}

// Comprobación antes de emitir o grabar: cada línea dice si está bien, si conviene mirarla o si está mal.
static class Review
{
    public static Dictionary<string, object> Get()
    {
        var rows = new List<object>();
        Action<string, string, string> row = (name, state, text) => rows.Add(new Dictionary<string, object> { { "nombre", name }, { "estado", state }, { "texto", text } });
        bool obs = false;
        try { obs = Program.Obs.Review(row); }
        catch (DeckException) { rows.Clear(); }
        if (!obs) row("OBS", "mal", "No está conectado. Ábrelo en el PC.");
        if (Atem.Address != "")
        {
            if (!Atem.Connected) row("ATEM", "mal", Atem.Status());
            else if (Atem.On("negro")) row("ATEM", "mal", "La salida está fundida a negro.");
            else row("ATEM", "bien", "Al aire: " + Atem.OnAir + ".");
        }
        bool online, open; Health.Net(out online, out open);
        if (!online) row("Internet", "ojo", "Windows dice que no hay conexión. Para emitir hace falta.");
        else row("Internet", "bien", "Hay conexión.");
        var live = Phones.Live(); row("Teléfonos", "bien", (live.Count == 1 ? "1 conectado: " : live.Count + " conectados: ") + string.Join(", ", live.ToArray()) + ".");
        var power = WF.SystemInformation.PowerStatus;
        if (power.PowerLineStatus == WF.PowerLineStatus.Offline) row("Corriente", "ojo", "El PC funciona con batería" + (power.BatteryLifePercent <= 1 ? ", al " + Math.Round(power.BatteryLifePercent * 100) + " %" : "") + ". Enchúfalo.");
        if (Health.Restart()) row("Windows", "ojo", "Tiene pendiente un reinicio para actualizarse. Mejor hazlo antes.");
        return new Dictionary<string, object> { { "filas", rows }, { "conectado", obs }, { "grabando", Program.Obs.Recording }, { "directo", Program.Obs.Streaming } };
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
    public volatile bool Dropping;
    readonly Queue<long[]> frames = new Queue<long[]>();
    public volatile string Scene = "";
    public volatile HashSet<string> Muted = new HashSet<string>();
    string lastError = "";
    volatile string refusedKey; // última contraseña que OBS rechazó
    readonly AutoResetEvent wake = new AutoResetEvent(false);

    static string Key() { return Json.Str(Json.Obj(Program.Config, "obs"), "clave"); }
    public bool HasKey { get { return Key() != ""; } }
    public bool Refused { get { return !Connected && refusedKey != null && refusedKey == Key(); } }
    // true si OBS está en este PC y no en otro de la red.
    public bool Here
    {
        get
        {
            Uri u;
            string a = Json.Str(Json.Obj(Program.Config, "obs"), "direccion");
            return a == "" || !Uri.TryCreate(a, UriKind.Absolute, out u) || u.IsLoopback;
        }
    }

    // Corta la conexión actual y prueba enseguida con los datos nuevos.
    public void Retry()
    {
        refusedKey = null;
        ThreadPool.QueueUserWorkItem(delegate { lock (gate) Drop(); wake.Set(); });
    }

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
                if (!Connected) { Connected = true; refusedKey = null; lastError = ""; Program.Log("OBS conectado."); }
            }
            catch (Exception e)
            {
                lock (gate) Drop();
                var de = e as DeckException;
                ObsWatch.Gone();
                string msg = de != null ? de.Message : "";
                if (msg != "" && msg != lastError) Program.Log("OBS: " + msg);
                lastError = msg;
                wake.WaitOne(3000);
            }
            if (!Connected || !ObsWatch.Fast) { Thread.Sleep(700); continue; }
            for (int i = 0; i < 5 && Connected; i++)
            {
                Thread.Sleep(130);
                lock (gate) try { if (ws != null) Glance(); } catch (Exception) { Drop(); }
            }
        }
    }

    void Drop()
    {
        if (Connected) Program.Log("OBS desconectado.");
        if (Connected && (Streaming || Recording)) lostUntil = DateTime.UtcNow.AddSeconds(20);
        On = new HashSet<string>(); alerts = new List<string>(); quietSince = DateTime.MaxValue;
        Connected = false; Recording = false; Streaming = false; Dropping = false; Scene = "";
        Muted = new HashSet<string>(); heardOf = null; nextLists = DateTime.MinValue;
        if (ws != null) { ws.Dispose(); ws = null; }
    }

    void Connect()
    {
        ws = new ClientWebSocket();
        Hello(ws, 0);
    }

    // Conecta y se identifica. "events" dice qué avisos manda OBS por su cuenta: 0, ninguno.
    void Hello(ClientWebSocket ws, int events)
    {
        var cfg = Json.Obj(Program.Config, "obs");
        string url = Json.Str(cfg, "direccion");
        if (url == "") url = "ws://127.0.0.1:4455";
        using (var cts = new CancellationTokenSource(3000)) ws.ConnectAsync(new Uri(url), cts.Token).GetAwaiter().GetResult();
        var hello = Json.Obj(Receive(ws), "d");
        var id = new Dictionary<string, object> { { "rpcVersion", 1 }, { "eventSubscriptions", events } };
        var auth = Json.Obj(hello, "authentication");
        string key = Json.Str(cfg, "clave");
        if (auth == null) refusedKey = null;
        if (auth != null)
        {
            string secret = Hash(key + Json.Str(auth, "salt"));
            id["authentication"] = Hash(secret + Json.Str(auth, "challenge"));
        }
        Transmit(ws, new Dictionary<string, object> { { "op", 1 }, { "d", id } });
        try
        {
            if (Json.Str(Receive(ws), "op") != "2") throw new DeckException("no aceptó la conexión");
        }
        catch (DeckException)
        {
            if (auth != null) { refusedKey = key; throw new DeckException("la contraseña no es correcta"); }
            throw;
        }
    }

    static string Hash(string s)
    {
        using (var h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(s)));
    }

    static void Transmit(ClientWebSocket ws, object o)
    {
        var b = Encoding.UTF8.GetBytes(Json.Write(o));
        using (var cts = new CancellationTokenSource(3000))
            ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();
    }

    static Dictionary<string, object> Receive(ClientWebSocket ws)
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
        Transmit(ws, new Dictionary<string, object> { { "op", 6 }, { "d", d } });
        while (true)
        {
            var r = Json.Obj(Receive(ws), "d");
            if (Json.Str(r, "requestId") != id) continue;
            var st = Json.Obj(r, "requestStatus");
            if (Json.Str(st, "result") == "True") return Json.Obj(r, "responseData") ?? new Dictionary<string, object>();
            if (quiet) return null;
            string why = Json.Str(st, "code") == "600" ? "No existe ese nombre en OBS" : "OBS rechazó la acción";
            throw new DeckException(why);
        }
    }

    // Cuenta las grabaciones, para que cada una tenga su lista de momentos.
    int runs; bool wasRecording;
    void Seen(bool on) { if (on && !wasRecording) runs++; wasRecording = on; }

    static double Seconds(Dictionary<string, object> status)
    {
        if (Json.Str(status, "outputActive") != "True") return -1;
        double s = 0, n;
        foreach (string p in Json.Str(status, "outputTimecode").Split(':')) { double.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n); s = s * 60 + n; }
        return s;
    }

    // Segundos que llevan la grabación y el directo (-1 si no están en marcha) y la carpeta de los vídeos, si es de este PC.
    public void Times(out double rec, out double live, out int run, out string dir)
    {
        double a = -1, b = -1; int n = 0; string d = "";
        Act(delegate
        {
            a = Seconds(Request("GetRecordStatus", null, false)); b = Seconds(Request("GetStreamStatus", null, false));
            Seen(a >= 0); n = runs;
            if (Here) d = Json.Str(Request("GetRecordDirectory", null, true), "recordDirectory");
        });
        rec = a; live = b; run = n; dir = d;
    }

    // Momento en que empezaron, según OBS (0 si no están en marcha).
    long liveSince, recSince;
    static long Since(Dictionary<string, object> status) { double s = Seconds(status); return s < 0 ? 0 : DateTime.UtcNow.AddSeconds(-s).Ticks; }
    int For(bool on, ref long since) { long t = Interlocked.Read(ref since); return Connected && on && t > 0 ? Math.Max(0, (int)((DateTime.UtcNow.Ticks - t) / TimeSpan.TicksPerSecond)) : -1; }
    public int LiveFor { get { return For(Streaming, ref liveSince); } }
    public int RecordedFor { get { return For(Recording, ref recSince); } }

    // Las escenas, para los teléfonos que hacen de luz sin un ATEM.
    public void Lights(Dictionary<string, object> res)
    {
        var list = new List<object>(); string at = Scene, next = Preview; bool studio = Studio;
        if (Connected) foreach (string n in ObsPage.SceneNames) list.Add(new Dictionary<string, object> { { "id", "obs:" + n }, { "nombre", n }, { "luz", n == at ? "aire" : studio && n == next ? "previo" : "" } });
        res["obs"] = Connected; res["emite"] = Streaming || Recording; res["escenas"] = list; res["atem"] = Atem.Address != "";
    }

    void Refresh()
    {
        var taped = Request("GetRecordStatus", null, true);
        Recording = Json.Str(taped, "outputActive") == "True"; Interlocked.Exchange(ref recSince, Since(taped));
        Seen(Recording);
        var live = Request("GetStreamStatus", null, true);
        Streaming = Json.Str(live, "outputActive") == "True"; Interlocked.Exchange(ref liveSince, Since(live));
        Watch(live);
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
        Studio = Json.Str(Request("GetStudioModeEnabled", null, true), "studioModeEnabled") == "True";
        Preview = Studio ? Json.Str(Request("GetCurrentPreviewScene", null, true), "currentPreviewSceneName") : "";
        levels = ReadLevels();
        On = ReadOn();
        ObsWatch.Step(Recording, Streaming, Scene);
        long lost, total; long.TryParse(Json.Str(live, "outputSkippedFrames"), out lost); long.TryParse(Json.Str(live, "outputTotalFrames"), out total);
        Report.Step(Seconds(taped), Seconds(live), Scene, lost, total, Dropping, Json.Str(live, "outputReconnecting") == "True");
        Look(live);
        if (DateTime.UtcNow >= nextLists) { nextLists = DateTime.UtcNow.AddSeconds(3); Lists(); }
    }

    volatile bool Studio; volatile string Preview = "";
    volatile Dictionary<string, int[]> levels = new Dictionary<string, int[]>();
    DateTime prepared; volatile string preparedName = "";

    // Volumen y silencio de las fuentes que tienen un botón deslizador.
    Dictionary<string, int[]> ReadLevels()
    {
        var res = new Dictionary<string, int[]>();
        foreach (var b in Program.Buttons())
        {
            string v = Json.Str(b, "valor");
            if (Json.Str(b, "tipo") != "nivel" || !v.StartsWith("obs:") || res.ContainsKey(v.Substring(4))) continue;
            var vol = Request("GetInputVolume", Arg("inputName", v.Substring(4)), true);
            if (vol != null) res[v.Substring(4)] = new[] { Percent(vol), Json.Str(Request("GetInputMute", Arg("inputName", v.Substring(4)), true), "inputMuted") == "True" ? 1 : 0 };
        }
        return res;
    }
    static int Percent(Dictionary<string, object> vol) { return (int)Math.Round(Math.Min(1, Math.Pow(Num(vol, "inputVolumeMul"), 1 / 3.0)) * 100); }
    public int[] LevelOf(string name) { int[] one; return Connected && levels.TryGetValue(name, out one) ? one : new[] { -1, 0 }; }

    // Mira solo la escena, entre dos lecturas completas.
    void Glance()
    {
        string s = Json.Str(Request("GetCurrentProgramScene", null, true), "currentProgramSceneName");
        if (s == "") return;
        Scene = s; ObsWatch.Scene(s);
        if (Studio && Stage.Lamps) Preview = Json.Str(Request("GetCurrentPreviewScene", null, true), "currentPreviewSceneName");
    }

    // true si es la escena preparada en el modo estudio y todavía no está al aire.
    public bool IsNext(string v)
    {
        string name = v.StartsWith("escena:") ? v.Substring(7) : v.StartsWith("preparar:") ? v.Substring(9) : "";
        if (v.StartsWith("preparar:") && preparedName != name) return false; // con un toque más todavía no saldría al aire
        return name != "" && Connected && Studio && Preview == name && Scene != name;
    }

    // El primer toque prepara la escena en el modo estudio; el segundo la pasa al aire.
    // Al emitir, OBS deja preparada la escena anterior: esa no cuenta, para que nunca salga al aire con un solo toque.
    void Prepare(string name)
    {
        if (Json.Str(Request("GetCurrentProgramScene", null, false), "currentProgramSceneName") == name) throw new DeckException("«" + name + "» ya está al aire");
        bool on = Json.Str(Request("GetStudioModeEnabled", null, false), "studioModeEnabled") == "True";
        if (on && preparedName == name && Json.Str(Request("GetCurrentPreviewScene", null, true), "currentPreviewSceneName") == name)
        {
            // Un doble toque sin querer no la pasa al aire.
            if ((DateTime.UtcNow - prepared).TotalMilliseconds < 600) return;
            Request("TriggerStudioModeTransition", null, false);
            preparedName = "";
            return;
        }
        if (!on) Request("SetStudioModeEnabled", Arg("studioModeEnabled", true), false);
        Request("SetCurrentPreviewScene", Arg("sceneName", name), false);
        preparedName = name; prepared = DateTime.UtcNow;
    }

    public bool Review(Action<string, string, string> row)
    {
        if (!Connected) return false;
        Act(delegate
        {
            string scene = Json.Str(Request("GetCurrentProgramScene", null, false), "currentProgramSceneName"); object v; int all = 0, seen = 0;
            var items = Request("GetSceneItemList", Arg("sceneName", scene), true);
            if (items != null && items.TryGetValue("sceneItems", out v) && v is System.Collections.IEnumerable) foreach (var o in (System.Collections.IEnumerable)v) { all++; if (Json.Str(o as Dictionary<string, object>, "sceneItemEnabled") == "True") seen++; }
            row("Escena", seen > 0 ? "bien" : "mal", "Al aire: «" + scene + "»" + (seen > 0 ? "." : all == 0 ? ", pero está vacía." : ", pero todos sus elementos están ocultos."));

            var mics = new List<string>(); var off = new List<string>();
            var special = Request("GetSpecialInputs", null, true);
            for (int i = 1; i < 5; i++)
            {
                string name = Json.Str(special, "mic" + i);
                if (name == "") continue;
                mics.Add(name);
                if (Json.Str(Request("GetInputMute", Arg("inputName", name), true), "inputMuted") == "True") off.Add(name);
            }
            bool win = false; try { win = Audio.Muted(true); } catch (DeckException) { }
            if (win) row("Micrófono", "mal", "Está silenciado en Windows.");
            else if (mics.Count == 0) row("Micrófono", "ojo", "No hay ninguno en Ajustes → Audio de OBS. Si lo has añadido a la escena, comprueba que se oye.");
            else if (off.Count == mics.Count) row("Micrófono", "mal", "Está silenciado en OBS.");
            else if (off.Count > 0) row("Micrófono", "ojo", "Silenciado en OBS: " + string.Join(", ", off.ToArray()) + ".");
            else row("Micrófono", "bien", "Activado: " + string.Join(", ", mics.ToArray()) + ".");

            double free = Num(Request("GetStats", null, true), "availableDiskSpace") / 1024;
            if (free > 0) row("Espacio para grabar", free < 5 ? "mal" : free < 20 ? "ojo" : "bien", "Quedan " + Math.Floor(free) + " GB.");
        });
        return true;
    }

    DateTime nextLists; string heardOf; List<string> audible = new List<string>();

    // Escenas y fuentes con sonido, para la página «Mi OBS». Solo se pregunta por el sonido cuando cambian las fuentes.
    void Lists()
    {
        var scenes = new List<string>(); var inputs = new List<string>();
        Collect(Request("GetSceneList", null, true), "scenes", "sceneName", scenes);
        scenes.Reverse(); // OBS las da de abajo arriba
        Collect(Request("GetInputList", null, true), "inputs", "inputName", inputs);
        string all = string.Join("\n", inputs.ToArray());
        if (all != heardOf)
        {
            audible = inputs.FindAll(n => Request("GetInputVolume", Arg("inputName", n), true) != null);
            heardOf = all;
        }
        ObsPage.Take(scenes, audible);
    }

    volatile HashSet<string> On = new HashSet<string>();
    volatile List<string> alerts = new List<string>();
    DateTime quietSince = DateTime.MaxValue, lostUntil;

    // Botones encendidos de pausa, repetición, cámara virtual, modo estudio y elementos. Solo pregunta por los que existen.
    HashSet<string> ReadOn()
    {
        var on = new HashSet<string>(); var seen = new HashSet<string>();
        foreach (var b in Program.Buttons())
        {
            string v = Json.Str(b, "valor"), kind = Json.Str(b, "tipo"); if (kind == "bajamusica") { v = Duck.Filter(v); kind = "obs"; }
            if (kind != "obs" || !seen.Add(v)) continue;
            bool yes = v == "pausa" ? Json.Str(Request("GetRecordStatus", null, true), "outputPaused") == "True"
                : v == "repeticion" ? Json.Str(Request("GetReplayBufferStatus", null, true), "outputActive") == "True"
                : v == "camara" ? Json.Str(Request("GetVirtualCamStatus", null, true), "outputActive") == "True"
                : v == "estudio" ? Json.Str(Request("GetStudioModeEnabled", null, true), "studioModeEnabled") == "True"
                : v.StartsWith("video:") ? Playing(Request("GetMediaInputStatus", Arg("inputName", v.Substring(6)), true))
                : v.StartsWith("filtro:") ? Json.Str(Filter(v, true), "filterEnabled") == "True"
                : v.StartsWith("mostrar:") ? Item(Scene, Half(v, 0), true) == 1
                : v.StartsWith("elemento:") && Item(Scene, v.Substring(9), true) == 1;
            if (yes) on.Add(v);
        }
        return on;
    }

    // Algunas acciones llevan dos datos: "filtro:Fuente → Filtro", "mostrar:Elemento → segundos" y "texto:Fuente → texto".
    const string Arrow = " \u2192 ";
    static string Half(string v, int which)
    {
        v = v.Substring(v.IndexOf(':') + 1); int k = v.IndexOf(Arrow);
        return which == 0 ? (k < 0 ? v : v.Substring(0, k)) : k < 0 ? "" : v.Substring(k + Arrow.Length);
    }

    static readonly string[] OneName = { "elemento", "escena", "preparar", "silenciar", "video", "reiniciar", "pararvideo", "recargar" };
    public static void Check(string v)
    {
        if (System.Text.RegularExpressions.Regex.IsMatch(v, "^(stream|grabar|repeticion|camara|estudio)(:si|:no)?\\z") || Array.IndexOf(new[] { "pausa", "guardar", "pasar", "captura" }, v) >= 0) return;
        int k = v.IndexOf(':'), s; string kind = k < 0 ? "" : v.Substring(0, k);
        if (Array.IndexOf(OneName, kind) >= 0 && v.Length > k + 1) return;
        if (kind == "filtro" && Half(v, 0) != "" && Half(v, 1) != "") return;
        if (kind == "mostrar" && Half(v, 0) != "") { if (!int.TryParse(Half(v, 1), out s) || s < 1 || s > 600) throw new DeckException("el elemento puede mostrarse de 1 a 600 segundos"); return; }
        if (kind == "texto" && Half(v, 0) != "") { if (Half(v, 1).Length > MostText) throw new DeckException("el texto puede tener " + MostText + " letras como mucho"); return; }
        throw new DeckException("falta el nombre de la escena, fuente o elemento de OBS");
    }

    Dictionary<string, object> Filter(string v, bool quiet)
    {
        var d = Arg("sourceName", Half(v, 0)); d["filterName"] = Half(v, 1);
        return Request("GetSourceFilter", d, quiet);
    }

    static bool Playing(Dictionary<string, object> media)
    {
        string s = Json.Str(media, "mediaState");
        return s == "OBS_MEDIA_STATE_PLAYING" || s == "OBS_MEDIA_STATE_OPENING" || s == "OBS_MEDIA_STATE_BUFFERING";
    }

    void MediaDo(string name, string what)
    {
        var d = Arg("inputName", name); d["mediaAction"] = "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_" + what;
        Request("TriggerMediaInputAction", d, false);
    }

    // 1 seguir, 0 pausar, 2 desde el principio y 3 parar.
    public void Video(string name, int how)
    {
        Act(delegate
        {
            string s = Json.Str(Request("GetMediaInputStatus", Arg("inputName", name), false), "mediaState");
            // Uno terminado o parado no sigue: hay que volver a empezarlo.
            MediaDo(name, how == 3 ? "STOP" : how == 0 ? "PAUSE" : how == 1 && s == "OBS_MEDIA_STATE_PAUSED" ? "PLAY" : "RESTART");
        });
    }

    const int MostText = 1000;
    public void SetText(string name, string text)
    {
        if (text.Length > MostText) throw new DeckException("El texto puede tener " + MostText + " letras como mucho");
        Act(delegate { var d = Arg("inputName", name); d["inputSettings"] = Arg("text", text); d["overlay"] = true; Request("SetInputSettings", d, false); });
    }

    // Guarda la imagen que está al aire junto a las grabaciones, con todo su tamaño. Devuelve el nombre del archivo.
    // Pone los gráficos de MiDeck en una escena, o en todas si no se dice ninguna. Donde ya están no los repite.
    public int AddGraphic(string scene, string url)
    {
        int added = 0;
        Act(delegate
        {
            var names = new List<string>();
            foreach (var o in Program.Items(Request("GetSceneList", null, false), "scenes")) names.Add(Json.Str(o, "sceneName"));
            if (scene != "") { if (!names.Contains(scene)) throw new DeckException("Esa escena ya no existe en OBS"); names = new List<string> { scene }; }
            var size = Request("GetVideoSettings", null, true); int w = size == null ? 0 : (int)Num(size, "baseWidth"), h = size == null ? 0 : (int)Num(size, "baseHeight"); if (w < 100 || h < 100) { w = 1920; h = 1080; }
            var set = new Dictionary<string, object> { { "url", url }, { "width", w }, { "height", h } };
            var old = Request("GetInputSettings", Arg("inputName", Graphic.Source), true);
            if (old != null) { var c = Arg("inputName", Graphic.Source); c["inputSettings"] = set; Request("SetInputSettings", c, false); }
            foreach (string s in names)
            {
                var d = Arg("sceneName", s); d["sourceName"] = Graphic.Source;
                if (old != null && Request("GetSceneItemId", d, true) != null) continue;
                if (old == null) { var c = Arg("sceneName", s); c["inputName"] = Graphic.Source; c["inputKind"] = "browser_source"; c["inputSettings"] = set; Request("CreateInput", c, false); old = c; }
                else Request("CreateSceneItem", d, false);
                added++;
            }
        });
        return added;
    }

    public string Capture()
    {
        string file = "Captura " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".png";
        Act(delegate
        {
            var d = Arg("sourceName", Json.Str(Request("GetCurrentProgramScene", null, false), "currentProgramSceneName"));
            d["imageFormat"] = "png"; d["imageFilePath"] = Json.Str(Request("GetRecordDirectory", null, false), "recordDirectory").TrimEnd('/', '\\') + "/" + file;
            Request("SaveSourceScreenshot", d, false);
        });
        return file;
    }

    // Elementos que se están mostrando un rato, y el número de la última vez: si cambia, la cuenta anterior ya no vale.
    readonly Dictionary<string, int> showing = new Dictionary<string, int>(); int shows;

    // Muestra un elemento y lo oculta al pasar los segundos. Otro toque antes de tiempo lo oculta ya.
    void ShowFor(string name, int seconds)
    {
        string scene = Json.Str(Request("GetCurrentProgramScene", null, false), "currentProgramSceneName"), k = scene + "\n" + name;
        var d = Arg("sceneName", scene); d["sourceName"] = name;
        var found = Request("GetSceneItemId", d, true);
        if (found == null) throw new DeckException("«" + name + "» no está en la escena actual");
        int id = (int)Num(found, "sceneItemId"), turn = ++shows;
        bool ours, seen = Item(scene, name, true) == 1;
        lock (showing) { ours = showing.Remove(k) && seen; if (!ours) showing[k] = turn; }
        Put(scene, id, !ours);
        if (ours) return;
        new Thread(delegate()
        {
            Thread.Sleep(seconds * 1000);
            // Si OBS se ha desconectado, se sigue intentando un rato: no debe quedarse en pantalla.
            for (int i = 0; i < 30; i++)
            {
                lock (showing) { int now; if (!showing.TryGetValue(k, out now) || now != turn) return; }
                try { Act(delegate { Put(scene, id, false); }); break; }
                catch (DeckException) { if (Connected) break; Thread.Sleep(2000); }
            }
            lock (showing) { int now; if (showing.TryGetValue(k, out now) && now == turn) showing.Remove(k); }
        }) { IsBackground = true }.Start();
    }

    void Put(string scene, int id, bool on) { var q = Arg("sceneName", scene); q["sceneItemId"] = id; q["sceneItemEnabled"] = on; Request("SetSceneItemEnabled", q, false); }

    // Nombres de las fuentes de OBS según su clase.
    static List<string> Kind(Dictionary<string, object> inputs, params string[] kinds)
    {
        var res = new List<string>(); object v;
        if (inputs != null && inputs.TryGetValue("inputs", out v) && v is System.Collections.IEnumerable)
            foreach (var o in (System.Collections.IEnumerable)v)
            {
                var d = o as Dictionary<string, object>; string kind = Json.Str(d, "inputKind");
                if (Array.Exists(kinds, x => kind.StartsWith(x))) res.Add(Json.Str(d, "inputName"));
            }
        return res;
    }
    static readonly string[] Texts = { "text_gdiplus", "text_ft2_source" }, Videos = { "ffmpeg_source", "vlc_source" };

    // Vídeos y textos, para el panel.
    void Extras(Dictionary<string, object> res, Dictionary<string, object> all)
    {
        var videos = new List<object>(); var texts = new List<object>();
        foreach (string n in Kind(all, Videos))
        {
            var m = Request("GetMediaInputStatus", Arg("inputName", n), true);
            if (m == null) continue;
            string s = Json.Str(m, "mediaState");
            videos.Add(new Dictionary<string, object> { { "nombre", n }, { "suena", Playing(m) }, { "pausa", s == "OBS_MEDIA_STATE_PAUSED" }, { "va", Num(m, "mediaCursor") }, { "dura", Num(m, "mediaDuration") } });
        }
        foreach (string n in Kind(all, Texts))
        {
            var set = Json.Obj(Request("GetInputSettings", Arg("inputName", n), true), "inputSettings");
            // Los que OBS lee de un archivo no se pueden cambiar así.
            if (set == null || Json.Str(set, "read_from_file") == "True" || Json.Str(set, "from_file") == "True") continue;
            texts.Add(new Dictionary<string, object> { { "nombre", n }, { "texto", Json.Str(set, "text") } });
        }
        res["videos"] = videos; res["textos"] = texts;
    }

    // Estado de un elemento de una escena: 1 visible, 0 oculto y -1 si no está. Si "read" es false, lo cambia.
    int Item(string scene, string name, bool read)
    {
        var d = Arg("sceneName", scene); d["sourceName"] = name;
        var found = Request("GetSceneItemId", d, true);
        if (found == null) return -1;
        var q = Arg("sceneName", scene); q["sceneItemId"] = (int)Num(found, "sceneItemId");
        bool on = Json.Str(Request("GetSceneItemEnabled", q, true), "sceneItemEnabled") == "True";
        if (read) return on ? 1 : 0;
        q["sceneItemEnabled"] = !on;
        Request("SetSceneItemEnabled", q, false);
        return on ? 0 : 1;
    }

    // Problemas mientras se emite o se graba, para avisar en el teléfono.
    void Look(Dictionary<string, object> live)
    {
        var res = new List<string>();
        if (Streaming || Recording)
        {
            if (Dropping) res.Add("OBS está perdiendo fotogramas.");
            if (Json.Str(live, "outputReconnecting") == "True") res.Add("El directo se ha cortado. OBS está intentando reconectar.");
            if (!Quiet()) quietSince = DateTime.MaxValue;
            else if (quietSince == DateTime.MaxValue) quietSince = DateTime.UtcNow;
            else if ((DateTime.UtcNow - quietSince).TotalSeconds >= 15) res.Add("Tu micrófono está silenciado.");
            double free = Recording ? Num(Request("GetStats", null, true), "availableDiskSpace") : 0;
            if (free > 0 && free < 5120) res.Add("Queda poco espacio para grabar.");
        }
        else quietSince = DateTime.MaxValue;
        alerts = res;
    }

    // true si está silenciado el micrófono de Windows o todos los que OBS usa como principales.
    volatile bool open;
    // OBS emite o graba con un micrófono abierto: lo que se diga por el intercom también se oiría ahí.
    public bool HotMic { get { return Connected && (Streaming || Recording) && open; } }
    bool Quiet()
    {
        try { if (Audio.Muted(true)) { open = false; return true; } } catch (DeckException) { }
        var special = Request("GetSpecialInputs", null, true);
        int mics = 0, off = 0;
        for (int i = 1; i < 5; i++)
        {
            string name = Json.Str(special, "mic" + i);
            if (name == "") continue;
            mics++;
            if (Json.Str(Request("GetInputMute", Arg("inputName", name), true), "inputMuted") == "True") off++;
        }
        open = mics > off;
        return mics > 0 && mics == off;
    }

    public List<string> Alerts()
    {
        if (!Connected && DateTime.UtcNow < lostUntil) return new List<string> { "Se perdió la conexión con OBS mientras emitía o grababa." };
        return Connected ? alerts : new List<string>();
    }

    // Avisa si en los últimos 10 segundos de directo se ha perdido un 2 % o más de los fotogramas.
    void Watch(Dictionary<string, object> live)
    {
        long lost, total, now = DateTime.UtcNow.Ticks;
        if (!Streaming || !long.TryParse(Json.Str(live, "outputSkippedFrames"), out lost) || !long.TryParse(Json.Str(live, "outputTotalFrames"), out total)) { frames.Clear(); Dropping = false; return; }
        while (frames.Count > 0 && (now - frames.Peek()[0] > 10 * TimeSpan.TicksPerSecond || frames.Peek()[2] > total)) frames.Dequeue();
        if (frames.Count > 0)
        {
            var old = frames.Peek();
            Dropping = total - old[2] >= 60 && (lost - old[1]) * 50 >= total - old[2];
        }
        frames.Enqueue(new[] { now, lost, total });
    }

    static Dictionary<string, object> Arg(string k, object v) { return new Dictionary<string, object> { { k, v } }; }

    // Todo lo que muestra el panel de OBS del teléfono. Se consulta solo mientras está abierto.
    public Dictionary<string, object> Panel()
    {
        var res = new Dictionary<string, object> { { "conectado", false } };
        if (!Connected) return res;
        lock (gate)
        {
            if (ws == null) return res;
            try
            {
                var live = Request("GetStreamStatus", null, true);
                var rec = Request("GetRecordStatus", null, true);
                res["directo"] = Json.Str(live, "outputActive") == "True";
                res["directoTiempo"] = Json.Str(live, "outputTimecode").Split('.')[0];
                res["reconectando"] = Json.Str(live, "outputReconnecting") == "True";
                long lost, total;
                long.TryParse(Json.Str(live, "outputSkippedFrames"), out lost); long.TryParse(Json.Str(live, "outputTotalFrames"), out total);
                res["perdidos"] = total > 0 ? Math.Round(lost * 100.0 / total, 1) : 0;
                res["perdiendo"] = Dropping;
                res["grabando"] = Json.Str(rec, "outputActive") == "True";
                res["grabandoTiempo"] = Json.Str(rec, "outputTimecode").Split('.')[0];
                var scenes = new List<string>();
                var list = Request("GetSceneList", null, true);
                Collect(list, "scenes", "sceneName", scenes);
                scenes.Reverse(); // OBS las da de abajo arriba
                res["escenas"] = scenes;
                res["escena"] = Json.Str(list, "currentProgramSceneName");
                var inputs = new List<string>(); var audio = new List<object>();
                var sources = Request("GetInputList", null, true);
                Collect(sources, "inputs", "inputName", inputs);
                foreach (string name in inputs)
                {
                    var vol = Request("GetInputVolume", Arg("inputName", name), true);
                    if (vol == null) continue; // no tiene sonido
                    double mul = Convert.ToDouble(vol["inputVolumeMul"], System.Globalization.CultureInfo.InvariantCulture);
                    audio.Add(new Dictionary<string, object> { { "nombre", name }, { "volumen", (int)Math.Round(Math.Min(1, Math.Pow(mul, 1 / 3.0)) * 100) },
                        { "silencio", Json.Str(Request("GetInputMute", Arg("inputName", name), true), "inputMuted") == "True" } });
                }
                res["audio"] = audio;
                More(res, live, rec, list); Extras(res, sources);
                res["conectado"] = true;
                return res;
            }
            catch (Exception) { Drop(); return new Dictionary<string, object> { { "conectado", false } }; }
        }
    }

    static double Num(Dictionary<string, object> d, string k)
    {
        object v;
        return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture) : 0;
    }

    double lastBytes; long lastTicks; int kbps;

    // Elementos de la escena, modo estudio, transición, repetición, cámara virtual y estado.
    // Lo que OBS no tiene disponible va como null.
    void More(Dictionary<string, object> res, Dictionary<string, object> live, Dictionary<string, object> rec, Dictionary<string, object> list)
    {
        res["pausa"] = Json.Str(rec, "outputPaused") == "True";
        foreach (var k in new[] { "repeticion:GetReplayBufferStatus", "camara:GetVirtualCamStatus" })
        {
            var one = k.Split(':');
            var r = Request(one[1], null, true);
            res[one[0]] = r == null ? null : (object)(Json.Str(r, "outputActive") == "True");
        }
        bool studio = Json.Str(Request("GetStudioModeEnabled", null, true), "studioModeEnabled") == "True";
        res["estudio"] = studio;
        res["previa"] = studio ? Json.Str(list, "currentPreviewSceneName") : "";
        string scene = studio && Json.Str(list, "currentPreviewSceneName") != "" ? Json.Str(list, "currentPreviewSceneName") : Json.Str(list, "currentProgramSceneName");
        res["escenaElementos"] = scene;
        var items = new List<object>();
        object v;
        var found = Request("GetSceneItemList", Arg("sceneName", scene), true);
        if (found != null && found.TryGetValue("sceneItems", out v) && v is System.Collections.IEnumerable)
            foreach (var o in (System.Collections.IEnumerable)v)
            {
                var d = o as Dictionary<string, object>;
                items.Add(new Dictionary<string, object> { { "id", (int)Num(d, "sceneItemId") }, { "nombre", Json.Str(d, "sourceName") }, { "visible", Json.Str(d, "sceneItemEnabled") == "True" } });
            }
        items.Reverse(); // como en OBS: arriba lo que tapa a lo demás
        res["elementos"] = items;
        var names = new List<string>();
        var all = Request("GetSceneTransitionList", null, true);
        Collect(all, "transitions", "transitionName", names);
        res["transiciones"] = names;
        res["transicion"] = Json.Str(all, "currentSceneTransitionName");
        var now = Request("GetCurrentSceneTransition", null, true);
        res["duracion"] = now == null || Json.Str(now, "transitionFixed") == "True" || Json.Str(now, "transitionDuration") == "" ? null : (object)(int)Num(now, "transitionDuration");
        var st = Request("GetStats", null, true);
        res["fps"] = Math.Round(Num(st, "activeFps"), 1);
        res["cpu"] = Math.Round(Num(st, "cpuUsage"), 1);
        res["libresGB"] = Math.Round(Num(st, "availableDiskSpace") / 1024, 1);
        // Velocidad real de subida, medida entre dos consultas.
        double bytes = Num(live, "outputBytes"); long ticks = DateTime.UtcNow.Ticks;
        double secs = (ticks - lastTicks) / (double)TimeSpan.TicksPerSecond;
        if (Json.Str(live, "outputActive") != "True" || bytes < lastBytes || secs > 10) { kbps = 0; lastBytes = bytes; lastTicks = ticks; }
        else if (secs >= 2) { kbps = (int)((bytes - lastBytes) * 8 / 1000 / secs); lastBytes = bytes; lastTicks = ticks; }
        res["kbps"] = kbps;
    }

    // Imagen de una escena, tal como la ve OBS. null si no se puede.
    public string Picture(string scene, int width)
    {
        string img = "";
        Act(delegate
        {
            var d = Arg("sourceName", scene);
            d["imageFormat"] = "jpg"; d["imageWidth"] = width > 240 ? 640 : 240; d["imageCompressionQuality"] = 60;
            img = Json.Str(Request("GetSourceScreenshot", d, true), "imageData");
        });
        int k = img.IndexOf(";base64,");
        return k > 0 && img.StartsWith("data:image/") ? "data:image/jpeg" + img.Substring(k) : null;
    }

    // Lo que sale de OBS, para los puestos de cámara: unas ocho imágenes por segundo, por otra conexión y solo mientras alguien mira.
    // Se hace una vez para todos los teléfonos.
    readonly object film = new object(); byte[] still; int stills, viewers; DateTime watched; bool filming;
    public void Viewer(int more) { Interlocked.Add(ref viewers, more); }
    // Con muchos teléfonos mirando van menos imágenes por segundo, para no llenar la Wi-Fi: 8, 6, 4 y 3.
    int Pace { get { int n = Thread.VolatileRead(ref viewers); return n <= 4 ? 125 : n <= 8 ? 170 : n <= 16 ? 250 : 330; } }
    public byte[] Final(ref int n)
    {
        lock (film)
        {
            watched = DateTime.UtcNow;
            if (!filming) { filming = true; new Thread(Film) { IsBackground = true }.Start(); }
            var end = DateTime.UtcNow.AddSeconds(1);
            while (stills == n) { int left = (int)(end - DateTime.UtcNow).TotalMilliseconds; if (left <= 0 || !Monitor.Wait(film, left)) return still; } // sin cambios: la misma, una vez por segundo
            n = stills; return still;
        }
    }
    static bool Same(byte[] a, byte[] b) { if (a == null || b == null || a.Length != b.Length) return a == b; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
    void Show(byte[] b) { lock (film) { if (Same(b, still)) return; still = b; stills++; Monitor.PulseAll(film); } }

    static Dictionary<string, object> Ask(ClientWebSocket w, string type, Dictionary<string, object> data, ref int id)
    {
        string me = "f" + ++id;
        Transmit(w, new Dictionary<string, object> { { "op", 6 }, { "d", new Dictionary<string, object> { { "requestType", type }, { "requestId", me }, { "requestData", data ?? new Dictionary<string, object>() } } } });
        while (true) { var r = Json.Obj(Receive(w), "d"); if (Json.Str(r, "requestId") == me) return Json.Obj(r, "responseData"); }
    }

    void Film()
    {
        while (true)
        {
            lock (film) if ((DateTime.UtcNow - watched).TotalSeconds > 3) { filming = false; still = null; return; }
            if (!Connected) { Show(null); Thread.Sleep(300); continue; }
            try
            {
                using (var w = new ClientWebSocket())
                {
                    Hello(w, 0);
                    int id = 0;
                    while (Connected && (DateTime.UtcNow - watched).TotalSeconds <= 3)
                    {
                        var next = DateTime.UtcNow.AddMilliseconds(Pace);
                        var d = Arg("sourceName", Json.Str(Ask(w, "GetCurrentProgramScene", null, ref id), "currentProgramSceneName"));
                        d["imageFormat"] = "jpg"; d["imageWidth"] = 640; d["imageCompressionQuality"] = 60;
                        string img = Json.Str(Ask(w, "GetSourceScreenshot", d, ref id), "imageData"); int k = img.IndexOf(";base64,");
                        Show(k > 0 ? Convert.FromBase64String(img.Substring(k + 8)) : null);
                        int left = (int)(next - DateTime.UtcNow).TotalMilliseconds; if (left > 0) Thread.Sleep(left);
                    }
                }
            }
            catch (Exception) { Show(null); Thread.Sleep(1000); }
        }
    }

    // Órdenes del panel de OBS. Dicen el estado que se quiere, para que un toque repetido no lo deshaga.
    public void Set(string what, string name, int v, int id)
    {
        Act(delegate
        {
            if (what == "pausa") Request(v > 0 ? "PauseRecord" : "ResumeRecord", null, false);
            else if (what == "guardar") Request("SaveReplayBuffer", null, false);
            else if (what == "repeticion" || what == "camara")
            {
                string kind = what == "camara" ? "VirtualCam" : "ReplayBuffer";
                bool on = Json.Str(Request("Get" + kind + "Status", null, false), "outputActive") == "True";
                if (on != (v > 0)) Request((v > 0 ? "Start" : "Stop") + kind, null, false);
            }
            else if (what == "estudio") Request("SetStudioModeEnabled", Arg("studioModeEnabled", v > 0), false);
            else if (what == "previa") Request("SetCurrentPreviewScene", Arg("sceneName", name), false);
            else if (what == "pasar") Request("TriggerStudioModeTransition", null, false);
            else if (what == "transicion") Request("SetCurrentSceneTransition", Arg("transitionName", name), false);
            else if (what == "duracion") Request("SetCurrentSceneTransitionDuration", Arg("transitionDuration", Math.Max(50, Math.Min(20000, v))), false);
            else if (what == "elemento")
            {
                var d = Arg("sceneName", name);
                d["sceneItemId"] = id; d["sceneItemEnabled"] = v > 0;
                Request("SetSceneItemEnabled", d, false);
            }
            else if (what == "directo" || what == "grabar")
            {
                string kind = what == "directo" ? "Stream" : "Record";
                bool on = Json.Str(Request("Get" + kind + "Status", null, false), "outputActive") == "True";
                if (on != (v > 0)) Request((v > 0 ? "Start" : "Stop") + kind, null, false);
            }
            else if (what == "escena") Request("SetCurrentProgramScene", Arg("sceneName", name), false);
            else
            {
                var d = Arg("inputName", name);
                if (what == "volumen") d["inputVolumeMul"] = Math.Pow(Math.Max(0, Math.Min(100, v)) / 100.0, 3);
                else d["inputMuted"] = v > 0;
                Request(what == "volumen" ? "SetInputVolume" : "SetInputMute", d, false);
            }
        });
    }

    // Nivel de sonido de cada fuente, unas diez veces por segundo. Va por otra conexión, abierta solo mientras se mira,
    // para que estos avisos no se mezclen con las respuestas de la principal.
    public void Meters(Func<bool> ended, Action<string> send)
    {
        while (!ended())
        {
            if (!Connected) { Thread.Sleep(300); continue; }
            try
            {
                using (var w = new ClientWebSocket())
                {
                    Hello(w, 1 << 16);
                    var top = new Dictionary<string, double[]>();
                    var last = DateTime.UtcNow;
                    while (!ended() && Connected)
                    {
                        var d = Json.Obj(Receive(w), "d");
                        if (Json.Str(d, "eventType") != "InputVolumeMeters") continue;
                        Peaks(Json.Obj(d, "eventData"), top);
                        if ((DateTime.UtcNow - last).TotalMilliseconds < 90) continue;
                        var res = new List<object>();
                        foreach (var k in top) res.Add(new object[] { k.Key, Decibels(k.Value[0]), Decibels(k.Value[1]) });
                        send(Json.Write(new Dictionary<string, object> { { "niveles", res } }));
                        top.Clear(); last = DateTime.UtcNow;
                    }
                }
            }
            catch (Exception) { for (int i = 0; i < 10 && !ended(); i++) Thread.Sleep(200); }
        }
    }

    // De cada canal llegan la media, el pico tras el volumen (0 si está silenciada) y el pico de entrada.
    static void Peaks(Dictionary<string, object> data, Dictionary<string, double[]> top)
    {
        object v;
        if (data == null || !data.TryGetValue("inputs", out v) || !(v is System.Collections.IEnumerable)) return;
        foreach (var o in (System.Collections.IEnumerable)v)
        {
            var one = o as Dictionary<string, object>;
            string name = Json.Str(one, "inputName");
            if (name == "") continue;
            double[] max;
            if (!top.TryGetValue(name, out max)) top[name] = max = new double[2];
            if (!one.TryGetValue("inputLevelsMul", out v) || !(v is System.Collections.IEnumerable)) continue;
            foreach (var channel in (System.Collections.IEnumerable)v)
            {
                var l = channel as System.Collections.IList;
                if (l == null || l.Count < 3) continue;
                for (int i = 0; i < 2; i++) max[i] = Math.Max(max[i], Convert.ToDouble(l[i + 1], System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }

    static double Decibels(double mul) { return mul <= 0.00001 ? -100 : Math.Floor(200 * Math.Log10(mul)) / 10; }

    // Nombres de escenas y fuentes de audio, para el editor.
    public Dictionary<string, object> Names()
    {
        var scenes = new List<string>(); var inputs = new List<string>(); var items = new List<string>();
        var videos = new List<string>(); var texts = new List<string>(); var webs = new List<string>(); var filters = new List<string>();
        if (Connected) lock (gate)
        {
            try
            {
                if (ws != null)
                {
                    Collect(Request("GetSceneList", null, true), "scenes", "sceneName", scenes);
                    var all = Request("GetInputList", null, true);
                    Collect(all, "inputs", "inputName", inputs);
                    scenes.Reverse();
                    videos = Kind(all, Videos); texts = Kind(all, Texts); webs = Kind(all, "browser_source");
                    var owners = new List<string>(inputs); owners.AddRange(scenes);
                    foreach (string s in owners) { var one = new List<string>(); Collect(Request("GetSourceFilterList", Arg("sourceName", s), true), "filters", "filterName", one); foreach (string f in one) filters.Add(s + Arrow + f); }
                    if (ObsPage.Audio.Count > 0) inputs = inputs.FindAll(ObsPage.Audio.Contains); // solo las que suenan
                    foreach (string s in scenes) Collect(Request("GetSceneItemList", Arg("sceneName", s), true), "sceneItems", "sourceName", items);
                }
            }
            catch (Exception) { Drop(); }
        }
        return new Dictionary<string, object> { { "conectado", Connected }, { "escenas", scenes }, { "fuentes", inputs }, { "elementos", new List<string>(new SortedSet<string>(items)) }, { "videos", videos }, { "textos", texts }, { "web", webs }, { "filtros", filters } };
    }

    static void Collect(Dictionary<string, object> r, string list, string key, List<string> to)
    {
        object v;
        if (r == null || !r.TryGetValue(list, out v)) return;
        var e = v as System.Collections.IEnumerable;
        if (e != null) foreach (var o in e) to.Add(Json.Str(o as Dictionary<string, object>, key));
    }

    void Act(Action what)
    {
        if (!Connected) throw new DeckException("OBS no está conectado");
        lock (gate)
        {
            if (ws == null) throw new DeckException("OBS no está conectado");
            try { what(); }
            catch (DeckException) { throw; }
            catch (Exception) { Drop(); throw new DeckException("Se perdió la conexión con OBS"); }
        }
    }

    // Una petición suelta. Con "quiet", null si OBS la rechaza.
    public Dictionary<string, object> Call(string type, bool quiet, params object[] kv)
    {
        Dictionary<string, object> d = kv.Length == 0 ? null : new Dictionary<string, object>(), r = null;
        for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
        Act(delegate { r = Request(type, d, quiet); }); return r;
    }
    public List<string> Sounds() { return audible; }

    public void Do(string v)
    {
        // Con :si o :no se dice el estado que se quiere; repetirlo no lo deshace.
        var p = v.Split(':');
        if (p.Length == 2 && (p[1] == "si" || p[1] == "no") && Array.IndexOf(new[] { "stream", "grabar", "repeticion", "camara", "estudio" }, p[0]) >= 0) { Set(p[0] == "stream" ? "directo" : p[0], "", p[1] == "si" ? 1 : 0, 0); return; }
        if (v == "captura") { Capture(); return; }
        if (v.StartsWith("texto:")) { SetText(Half(v, 0), Half(v, 1)); return; }
        if (v.StartsWith("reiniciar:") || v.StartsWith("pararvideo:")) { Video(Half(v, 0), v[0] == 'r' ? 2 : 3); return; }
        Act(delegate
        {
            if (v == "stream") Request("ToggleStream", null, false);
            else if (v == "grabar") Request("ToggleRecord", null, false);
            else if (v == "pausa")
            {
                if (Json.Str(Request("GetRecordStatus", null, false), "outputActive") != "True") throw new DeckException("No estás grabando");
                Request("ToggleRecordPause", null, false);
            }
            else if (v == "repeticion" || v == "guardar")
            {
                var r = Request("GetReplayBufferStatus", null, true);
                if (r == null) throw new DeckException("Activa el búfer de repetición en los ajustes de salida de OBS");
                if (v == "guardar" && Json.Str(r, "outputActive") != "True") throw new DeckException("Enciende antes la repetición en OBS");
                Request(v == "guardar" ? "SaveReplayBuffer" : "ToggleReplayBuffer", null, false);
            }
            else if (v == "camara")
            {
                if (Request("GetVirtualCamStatus", null, true) == null) throw new DeckException("La cámara virtual no está disponible en OBS");
                Request("ToggleVirtualCam", null, false);
            }
            else if (v == "estudio" || v == "pasar")
            {
                bool on = Json.Str(Request("GetStudioModeEnabled", null, false), "studioModeEnabled") == "True";
                if (v == "estudio") Request("SetStudioModeEnabled", Arg("studioModeEnabled", !on), false);
                else if (!on) throw new DeckException("Enciende antes el modo estudio");
                else Request("TriggerStudioModeTransition", null, false);
            }
            else if (v.StartsWith("elemento:"))
            {
                string scene = Json.Str(Request("GetCurrentProgramScene", null, false), "currentProgramSceneName");
                if (Item(scene, v.Substring(9), false) < 0) throw new DeckException("«" + v.Substring(9) + "» no está en la escena actual");
            }
            else if (v.StartsWith("video:"))
            {
                string name = v.Substring(6); var now = Request("GetMediaInputStatus", Arg("inputName", name), false);
                MediaDo(name, Playing(now) ? "PAUSE" : Json.Str(now, "mediaState") == "OBS_MEDIA_STATE_PAUSED" ? "PLAY" : "RESTART");
            }
            else if (v.StartsWith("filtro:"))
            {
                bool on = Json.Str(Filter(v, false), "filterEnabled") == "True";
                var d = Arg("sourceName", Half(v, 0)); d["filterName"] = Half(v, 1); d["filterEnabled"] = !on;
                Request("SetSourceFilterEnabled", d, false);
            }
            else if (v.StartsWith("mostrar:")) ShowFor(Half(v, 0), int.Parse(Half(v, 1)));
            else if (v.StartsWith("recargar:")) { var d = Arg("inputName", v.Substring(9)); d["propertyName"] = "refreshnocache"; Request("PressInputPropertiesButton", d, false); }
            else if (v.StartsWith("preparar:")) Prepare(v.Substring(9));
            else if (v.StartsWith("escena:")) Request("SetCurrentProgramScene", Arg("sceneName", v.Substring(7)), false);
            else if (v.StartsWith("silenciar:")) Request("ToggleInputMute", Arg("inputName", v.Substring(10)), false);
            else throw new DeckException("Acción de OBS desconocida: " + v);
        });
    }

    public bool IsActive(string v)
    {
        if (!Connected) return false;
        if (v == "stream") return Streaming;
        if (v == "grabar") return Recording;
        if (v.StartsWith("escena:")) return Scene == v.Substring(7);
        if (v.StartsWith("preparar:")) return Scene == v.Substring(9);
        if (v.StartsWith("silenciar:")) return Muted.Contains(v.Substring(10));
        return On.Contains(v);
    }
}

// Lo que suena en el PC, según Windows (Spotify, navegadores y otros). Necesita Windows 10 1809 o posterior.
static class Media
{
    public class Track
    {
        public string Title = "", Artist = "", Cover = "", Id = "";
        public bool Playing, Next, Prev, Seek;
        public double Position, Length, Rate = 1;
        public DateTime At;
        public Track Copy() { return (Track)MemberwiseClone(); }
        public string Key { get { return Title + "\n" + Artist; } }
        // Los programas solo avisan de vez en cuando: el avance se calcula aquí.
        public double Where { get { return Math.Max(0, Math.Min(Length, Position + (Playing ? Math.Max(0, (DateTime.UtcNow - At).TotalSeconds) * Rate : 0))); } }
    }
    public class Source { public string Id = "", Name = ""; public bool Playing; }
    public static volatile Track Now;
    static volatile string coverId = "", cover = "";
    static readonly object gate = new object();
    static readonly AutoResetEvent wake = new AutoResetEvent(false); // una orden del teléfono se atiende sin esperar
    static List<Source> sources = new List<Source>();
    static DateTime looked, stopAt = DateTime.MaxValue, movedAt;
    static int stopMinutes;
    static double movedTo, loopA, loopB, loopLength, endLength;
    static string loopKey = "", endKey = "", movedKey = "";

    public static void Loop()
    {
        while (true)
        {
            int wait = 1000;
            try { Reader.Read(); if (Watch()) wait = 200; }
            catch (TypeLoadException) { return; } // este Windows no ofrece la función
            catch (FileNotFoundException) { return; }
            catch (Exception) { Now = null; Reader.Reset(); wait = 3000; }
            wake.WaitOne(wait);
        }
    }

    public static object State()
    {
        var t = Now;
        if (t == null) return null;
        return new Dictionary<string, object> { { "titulo", t.Title }, { "artista", t.Artist }, { "suena", t.Playing }, { "caratula", t.Cover },
            { "siguiente", t.Next }, { "anterior", t.Prev }, { "pos", (int)t.Where }, { "dur", (int)t.Length } };
    }

    // Todo lo que enseña el panel de vídeo del teléfono.
    public static object Panel()
    {
        looked = DateTime.UtcNow;
        var d = State() as Dictionary<string, object> ?? new Dictionary<string, object>();
        var t = Now;
        lock (gate)
        {
            d["hay"] = t != null; d["mover"] = t != null && t.Seek && t.Length > 0; d["ritmo"] = t == null ? 1 : t.Rate; d["fuente"] = t == null ? "" : t.Id;
            d["fuentes"] = sources.ConvertAll(s => (object)new Dictionary<string, object> { { "id", s.Id }, { "nombre", s.Name }, { "suena", s.Playing } });
            bool loop = t != null && loopKey == t.Key;
            d["desde"] = loop ? (int)loopA : -1; d["hasta"] = loop && loopB > 0 ? (int)loopB : -1;
            d["alfin"] = t != null && endKey == t.Key;
            d["parar"] = stopAt == DateTime.MaxValue ? -1 : (int)Math.Max(0, Math.Ceiling((stopAt - DateTime.UtcNow).TotalSeconds)); d["minutos"] = stopMinutes;
        }
        d["youtube"] = Tube.Ready();
        return d;
    }

    static Track Need()
    {
        var t = Now;
        if (t == null) throw new DeckException("No hay nada sonando");
        return t;
    }

    public static void Seek(double to)
    {
        var t = Need();
        if (!t.Seek || t.Length <= 0) throw new DeckException("Este programa no deja mover el avance");
        // Justo al final saltaría al siguiente vídeo.
        to = Math.Max(0, Math.Min(to, t.Length - 1));
        bool ok;
        try { ok = Reader.Seek(t.Id, to); } catch (DeckException) { throw; } catch (Exception) { ok = false; }
        if (!ok) throw new DeckException("El programa no aceptó la orden");
        lock (gate) { movedTo = to; movedAt = DateTime.UtcNow; movedKey = t.Key; }
        var n = Now;
        Hold(t);
        if (n != null && n.Key == t.Key) { n = n.Copy(); n.Position = to; n.At = DateTime.UtcNow; Now = n; }
    }

    public static void Jump(double seconds) { Seek(Need().Where + seconds); }

    // Repetir un tramo: primero se marca dónde empieza y luego dónde acaba.
    public static void Part(string what)
    {
        var t = Need();
        lock (gate)
        {
            if (what == "quitar") { loopKey = ""; return; }
            if (!t.Seek || t.Length <= 0) throw new DeckException("Este programa no deja mover el avance");
            if (what == "desde") { loopA = t.Where; if (loopKey != t.Key || loopB < loopA + 1) loopB = 0; loopKey = t.Key; loopLength = t.Length; }
            else
            {
                if (what != "hasta") throw new DeckException("Orden desconocida");
                if (loopKey != t.Key) { loopKey = t.Key; loopA = 0; loopLength = t.Length; }
                if (t.Where < loopA + 1) throw new DeckException("El final tiene que ir después del principio");
                loopB = t.Where;
            }
        }
        Hold(t);
    }

    // Parar sola: dentro de unos minutos, o al terminar lo que suena para que no empiece otro vídeo.
    public static void StopIn(int minutes)
    {
        if (minutes < -1 || minutes > 720) throw new DeckException("elige entre 1 y 720 minutos");
        var t = minutes == -1 ? Need() : null;
        if (t != null && t.Length <= 0) throw new DeckException("Este programa no dice cuánto dura");
        lock (gate)
        {
            stopAt = minutes > 0 ? DateTime.UtcNow.AddMinutes(minutes) : DateTime.MaxValue; stopMinutes = minutes;
            endKey = t == null ? "" : t.Key; endLength = t == null ? 0 : t.Length;
        }
        if (t != null) Hold(t);
    }

    public static void Choose(string id)
    {
        bool known; lock (gate) known = sources.Exists(x => x.Id == id);
        if (!known) throw new DeckException("Ese programa ya no está sonando");
        Reader.Choose(id); wake.Set();
    }

    // Con dos programas sonando, Windows cambia de principal cuando quiere: el teléfono sigue con el que recibió la orden.
    static void Hold(Track t) { Reader.Choose(t.Id); wake.Set(); }

    // Un anuncio conserva el título pero dura otra cosa: mientras tanto no se toca nada.
    static bool Same(double a, double b) { return Math.Abs(a - b) < 2; }

    // Devuelve si conviene mirar más a menudo.
    static bool Watch()
    {
        var t = Now; bool pause = false, close = false; double to = -1;
        lock (gate)
        {
            if (DateTime.UtcNow >= stopAt) { stopAt = DateTime.MaxValue; pause = t != null && t.Playing; }
            if (t == null) return false;
            if (endKey != "" && endKey != t.Key) endKey = "";
            if (loopKey != "" && loopKey != t.Key) loopKey = "";
            double left = (t.Length - t.Where) / Math.Max(0.25, t.Rate);
            if (endKey != "" && t.Playing && Same(t.Length, endLength))
            {
                if (left < 0.8) { endKey = ""; pause = true; }
                close = left < 5;
            }
            if (loopKey != "" && loopB > 0 && t.Playing && Same(t.Length, loopLength)) { close = true; if (t.Where >= loopB) to = loopA; }
        }
        try { if (pause) Reader.Do(t.Id, "pausar"); else if (to >= 0) Seek(to); }
        catch (DeckException) { }
        return close;
    }

    public static object Cover() { return new Dictionary<string, object> { { "id", coverId }, { "img", cover } }; }

    public static void Do(string what)
    {
        var t = Need(); bool ok;
        try { ok = Reader.Do(t.Id, what); } catch (DeckException) { throw; } catch (Exception) { ok = false; }
        if (!ok) throw new DeckException("El programa no aceptó la orden");
    }

    // Pausa lo que suena, si suena algo.
    public static void Quiet()
    {
        var t = Now; if (t == null || !t.Playing) return;
        try { Reader.Do(t.Id, "pausar"); } catch (Exception) { }
        wake.Set();
    }

    // Aparte, para que MiDeck funcione aunque falten estos tipos de Windows.
    static class Reader
    {
        static WM.GlobalSystemMediaTransportControlsSessionManager manager;
        static string track = "", wanted = "";
        static int seen;
        static DateTime wantedAt;

        static T Wait<T>(WFn.IAsyncOperation<T> o)
        {
            for (int i = 0; i < 300 && o.Status == WFn.AsyncStatus.Started; i++) Thread.Sleep(10);
            if (o.Status == WFn.AsyncStatus.Started) { o.Cancel(); throw new TimeoutException(); }
            return o.GetResults();
        }

        public static void Reset() { manager = null; track = ""; }

        // Nombre del programa a partir del que le da Windows.
        static string NameOf(string app)
        {
            string a = app.ToLowerInvariant();
            foreach (var k in new[] { "chrome:Chrome", "msedge:Edge", "microsoftedge:Edge", "firefox:Firefox", "308046b0af4a39cb:Firefox", "brave:Brave", "opera:Opera", "vivaldi:Vivaldi", "spotify:Spotify", "vlc:VLC", "zunemusic:Reproductor multimedia" })
                if (a.Contains(k.Split(':')[0])) return k.Split(':')[1];
            string n = app.Substring(app.LastIndexOf('!') + 1);
            if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = Path.GetFileNameWithoutExtension(n);
            return n.Length > 24 ? n.Substring(0, 24) : n;
        }

        // Cada programa con su número: puede haber dos ventanas del mismo.
        static Dictionary<string, WM.GlobalSystemMediaTransportControlsSession> Sessions()
        {
            var res = new Dictionary<string, WM.GlobalSystemMediaTransportControlsSession>();
            foreach (var s in manager.GetSessions())
            {
                string app = s.SourceAppUserModelId ?? ""; int k = 1;
                while (res.ContainsKey(app + "#" + k)) k++;
                res[app + "#" + k] = s;
            }
            return res;
        }

        // La orden va siempre al programa que se estaba viendo en el teléfono.
        static WM.GlobalSystemMediaTransportControlsSession One(string id)
        {
            WM.GlobalSystemMediaTransportControlsSession s;
            if (manager == null || !Sessions().TryGetValue(id, out s)) throw new DeckException("Ese programa ya no está sonando");
            return s;
        }

        static bool Plays(WM.GlobalSystemMediaTransportControlsSession s) { return s.GetPlaybackInfo().PlaybackStatus == WM.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }

        // El programa elegido en el teléfono o, si no hay ninguno, el que Windows considera principal.
        static WM.GlobalSystemMediaTransportControlsSession Pick(out string id)
        {
            id = "";
            var s = manager.GetCurrentSession();
            bool list = (DateTime.UtcNow - looked).TotalSeconds < 5;
            var all = wanted == "" && !list ? null : Sessions();
            if (all != null)
            {
                if (list)
                {
                    var now = new List<Source>();
                    foreach (var o in all) now.Add(new Source { Id = o.Key, Name = NameOf(o.Value.SourceAppUserModelId ?? "") + (o.Key.EndsWith("#1") ? "" : " " + o.Key.Substring(o.Key.LastIndexOf('#') + 1)), Playing = Plays(o.Value) });
                    lock (gate) sources = now;
                }
                if (wanted != "")
                {
                    WM.GlobalSystemMediaTransportControlsSession w;
                    if (!all.TryGetValue(wanted, out w)) wanted = "";
                    else
                    {
                        if (Plays(w)) wantedAt = DateTime.UtcNow;
                        // Si lleva un minuto parado y suena otra cosa, se vuelve a lo que suena.
                        if ((DateTime.UtcNow - wantedAt).TotalSeconds < 60 || s == null || !Plays(s)) { id = wanted; return w; }
                        wanted = "";
                    }
                }
                if (s != null) foreach (var o in all) if (o.Value.SourceAppUserModelId == s.SourceAppUserModelId && (id == "" || Plays(o.Value) && !Plays(all[id]))) id = o.Key;
            }
            if (s != null && id == "") id = (s.SourceAppUserModelId ?? "") + "#1";
            return s;
        }

        public static void Choose(string id)
        {
            wantedAt = DateTime.UtcNow; wanted = id;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Read()
        {
#if PRUEBA
            if (Fake.On) { Now = Fake.Read(); return; }
#endif
            if (manager == null) manager = Wait(WM.GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            string id;
            var s = Pick(out id);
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
            var next = new Track { Title = title, Artist = artist, Cover = coverId, Id = id, Seek = info.Controls.IsPlaybackPositionEnabled,
                Playing = info.PlaybackStatus == WM.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                Next = info.Controls.IsNextEnabled, Prev = info.Controls.IsPreviousEnabled,
                Position = (line.Position - line.StartTime).TotalSeconds, Length = Math.Max(0, (line.EndTime - line.StartTime).TotalSeconds),
                Rate = info.PlaybackRate ?? 1, At = line.LastUpdatedTime.UtcDateTime };
            // Tras mover el avance, el programa puede tardar hasta seis segundos en dar la posición nueva.
            lock (gate) if (movedKey == next.Key && next.At < movedAt && (DateTime.UtcNow - movedAt).TotalSeconds < 8) { next.Position = movedTo; next.At = movedAt; }
            Now = next;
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
        public static bool Seek(string id, double to)
        {
#if PRUEBA
            return Fake.On && Fake.Seek(to); // en las pruebas nunca se toca un reproductor de verdad
#else
            var s = One(id);
            return Wait(s.TryChangePlaybackPositionAsync((s.GetTimelineProperties().StartTime + TimeSpan.FromSeconds(to)).Ticks));
#endif
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool Do(string id, string what)
        {
#if PRUEBA
            return Fake.On && Fake.Do(what);
#else
            var s = One(id);
            Choose(id);
            return Wait(what == "pausar" ? s.TryPauseAsync() : what == "siguiente" ? s.TrySkipNextAsync() : what == "anterior" ? s.TrySkipPreviousAsync() : s.TryTogglePlayPauseAsync());
#endif
        }
    }
}

#if PRUEBA
// Reproductor inventado: las pruebas no tocan lo que suena en el PC. "titulo|duración" en falso-media.txt.
static class Fake
{
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "falso-media.txt");
    static string title = ""; static double length, pos; static bool playing; static DateTime at;
    public static bool On { get { return File.Exists(FileName); } }
    static double Where { get { return Math.Min(length, pos + (playing ? (DateTime.UtcNow - at).TotalSeconds : 0)); } }
    public static Media.Track Read()
    {
        var p = File.ReadAllText(FileName).Split('|');
        if (p[0] != title || double.Parse(p[1]) != length) { title = p[0]; length = double.Parse(p[1]); pos = 0; playing = true; at = DateTime.UtcNow; }
        return new Media.Track { Title = title, Artist = "Canal de prueba", Id = "falso#1", Playing = playing, Next = true, Seek = length > 0, Length = length, Position = Where, At = DateTime.UtcNow };
    }
    public static bool Seek(double to) { pos = to; at = DateTime.UtcNow; return true; }
    public static bool Do(string what) { double w = Where; pos = w; at = DateTime.UtcNow; playing = what == "alternar" && !playing; return true; }
}
#endif

// Lo que solo se puede hacer con las teclas de YouTube: su ventana pasa delante y recibe la tecla.
static class Tube
{
    static readonly string[] Browsers = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen" };

    public static bool Ready()
    {
#if PRUEBA
        if (Fake.On) return true;
#endif
        return Wins.Tab("YouTube", Browsers) != "";
    }

    public static void Do(string what)
    {
        string key = what == "completa" ? "F" : what == "subtitulos" ? "C" : what == "cine" ? "T" : what == "lento" ? "Shift+Coma" : what == "rapido" ? "Shift+Punto" : null;
        if (key == null) throw new DeckException("Orden desconocida");
#if PRUEBA
        if (Fake.On) { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "control.log"), "youtube " + key + "\r\n"); return; }
#endif
        string w = Wins.Tab("YouTube", Browsers);
        if (w == "") throw new DeckException("Deja a la vista en el PC la pestaña de YouTube");
        Wins.Do("activar", w);
        Thread.Sleep(80);
        Keys.Press(key);
    }
}

// Búsqueda en YouTube desde el teléfono. El PC lee la página pública de resultados, sin cuenta ni clave, y abre el vídeo elegido.
static class TubeSearch
{
    const string Changed = "No pude leer los resultados de YouTube. Toca «Ver en el PC» para buscar allí.";

    static string Clean(string t)
    {
        t = System.Text.RegularExpressions.Regex.Replace(t ?? "", @"\s+", " ").Trim();
        if (t == "") throw new DeckException("Escribe qué quieres buscar");
        return t.Length > 100 ? t.Substring(0, 100) : t;
    }
    static string Url(string t) { return "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(t); }

    static string Page(string url)
    {
#if PRUEBA
        string fake = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "falso-youtube.html");
        if (File.Exists(fake)) return File.ReadAllText(fake, Encoding.UTF8);
#endif
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.UserAgent = "MiDeck"; q.Headers["Accept-Language"] = "es"; q.Timeout = q.ReadWriteTimeout = 5000; q.AutomaticDecompression = DecompressionMethods.GZip;
        var end = DateTime.UtcNow.AddSeconds(7);
        try
        {
            using (var a = q.GetResponse()) using (var s = a.GetResponseStream()) using (var m = new MemoryStream())
            {
                var b = new byte[32768]; int n;
                while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > 8 << 20 || DateTime.UtcNow > end) throw new DeckException("YouTube tarda demasiado. Prueba otra vez."); }
                return Encoding.UTF8.GetString(m.ToArray());
            }
        }
        catch (WebException) { throw new DeckException("El PC no pudo conectar con YouTube"); }
        catch (IOException) { throw new DeckException("El PC no pudo conectar con YouTube"); }
    }

    public static object Find(string text)
    {
        string h = Page(Url(Clean(text)) + "&hl=es");
        const string mark = "ytInitialData = "; int a = h.IndexOf(mark), z = a < 0 ? -1 : h.IndexOf(";</script>", a);
        if (z < 0) throw new DeckException(Changed);
        object all;
        try { all = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 400 }.DeserializeObject(h.Substring(a + mark.Length, z - a - mark.Length)); }
        catch (ArgumentException) { throw new DeckException(Changed); }
        catch (InvalidOperationException) { throw new DeckException(Changed); }
        var res = new List<object>(); Walk(all, res, new HashSet<string>());
        return new Dictionary<string, object> { { "videos", res } };
    }

    // Los textos vienen enteros o en trozos.
    static string Words(Dictionary<string, object> d, string k)
    {
        var o = Json.Obj(d, k); string t = Json.Str(o, "simpleText"); object l;
        if (t == "" && o != null && o.TryGetValue("runs", out l) && l is object[]) foreach (var x in (object[])l) t += Json.Str(x as Dictionary<string, object>, "text");
        return t.Length > 200 ? t.Substring(0, 200) : t;
    }

    public static bool IsId(string id) { return System.Text.RegularExpressions.Regex.IsMatch(id, @"^[A-Za-z0-9_-]{11}\z"); }

    static void Walk(object o, List<object> res, HashSet<string> seen)
    {
        if (res.Count >= 20) return;
        var d = o as Dictionary<string, object>;
        if (d != null)
        {
            var v = Json.Obj(d, "videoRenderer"); string id = Json.Str(v, "videoId");
            if (v != null && IsId(id) && seen.Add(id))
            {
                object bad; string live = v.TryGetValue("badges", out bad) ? new JavaScriptSerializer().Serialize(bad) : "";
                string views = Words(v, "shortViewCountText"), when = Words(v, "publishedTimeText");
                res.Add(new Dictionary<string, object> { { "id", id }, { "titulo", Words(v, "title") }, { "canal", Words(v, "ownerText") }, { "dura", Words(v, "lengthText") },
                    { "directo", live.Contains("LIVE_NOW") }, { "vistas", views }, { "fecha", when } });
            }
            foreach (var x in d.Values) Walk(x, res, seen);
        }
        else if (o is object[]) foreach (var x in (object[])o) Walk(x, res, seen);
    }

    // Lo que sonaba se para antes, para que no suenen dos cosas a la vez.
    public static void Open(string id) { if (!IsId(id)) throw new DeckException("Ese vídeo no existe"); Media.Quiet(); Show("https://www.youtube.com/watch?v=" + id); }
    public static void Play(string ids) { Media.Quiet(); Show(ids.IndexOf(',') < 0 ? "https://www.youtube.com/watch?v=" + ids : "https://www.youtube.com/watch_videos?video_ids=" + ids); }
    public static void See(string text) { Show(Url(Clean(text))); }

    static void Show(string url)
    {
#if PRUEBA
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "control.log"), "abre " + url + "\r\n");
#else
        try { using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { } }
        catch (Exception) { throw new DeckException("No se pudo abrir el navegador del PC"); }
#endif
    }
}

// Lista de reproducción y favoritos de YouTube, comunes a todos los teléfonos. Se guardan en youtube.json.
// Para poner la lista se usa la lista temporal de YouTube: va en una sola pestaña y él mismo pasa de un vídeo a otro.
static class TubeList
{
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "youtube.json");
    static readonly object gate = new object();
    static List<Dictionary<string, object>> list, favs;
    static readonly string[] Texts = { "titulo", "canal", "dura" };

    static Dictionary<string, object> Clean(Dictionary<string, object> v)
    {
        string id = Json.Str(v, "id"); if (!TubeSearch.IsId(id)) return null;
        var o = new Dictionary<string, object> { { "id", id }, { "directo", Json.Str(v, "directo") == "True" } };
        foreach (string k in Texts) { string t = Json.Str(v, k); o[k] = t.Length > 200 ? t.Substring(0, 200) : t; }
        return o;
    }

    static List<Dictionary<string, object>> Read(Dictionary<string, object> d, string k, int most)
    {
        var res = new List<Dictionary<string, object>>();
        foreach (var x in Program.Items(d, k)) { var o = Clean(x); if (o != null && res.Count < most && At(res, Json.Str(o, "id")) < 0) res.Add(o); }
        return res;
    }

    static void Load()
    {
        if (list != null) return;
        var d = new Dictionary<string, object>();
        try { if (File.Exists(FileName)) d = Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)) ?? d; list = Read(d, "lista", 50); favs = Read(d, "favoritos", 100); }
        catch (Exception)
        {
            // Se aparta en vez de borrarlo, por si se puede recuperar a mano.
            try { File.Copy(FileName, FileName + ".roto.tmp", true); } catch (Exception) { }
            Program.Log("youtube.json no se puede leer: la lista y los favoritos empiezan de cero."); list = new List<Dictionary<string, object>>(); favs = new List<Dictionary<string, object>>();
        }
    }

    static int At(List<Dictionary<string, object>> l, string id) { return l.FindIndex(x => Json.Str(x, "id") == id); }

    static Dictionary<string, object> All() { return new Dictionary<string, object> { { "lista", list }, { "favoritos", favs } }; }

    public static string State() { lock (gate) { Load(); return Json.Write(All()); } }

    public static string Do(string what, Dictionary<string, object> video)
    {
        string id = Json.Str(video, "id"), open = "";
        lock (gate)
        {
            Load(); int i = At(list, id), f = At(favs, id);
            var oldList = new List<Dictionary<string, object>>(list); var oldFavs = new List<Dictionary<string, object>>(favs);
            if (what == "vaciar") list.Clear();
            else if (what == "tocar")
            {
                if (list.Count == 0) throw new DeckException("La lista está vacía");
                if (i < 0) { if (id != "") throw new DeckException("Ese vídeo ya no está en la lista"); i = 0; }
                open = string.Join(",", list.Skip(i).Select(x => Json.Str(x, "id")).ToArray());
            }
            else
            {
                var v = Clean(video); if (v == null) throw new DeckException("Ese vídeo no existe");
                if (what == "poner") { if (i < 0) { if (list.Count >= 50) throw new DeckException("En la lista caben 50 vídeos"); list.Add(v); } }
                else if (what == "quitar") { if (i >= 0) list.RemoveAt(i); }
                else if (what == "subir") { if (i > 0) { var x = list[i]; list.RemoveAt(i); list.Insert(i - 1, x); } }
                else if (what == "favorito") { if (f < 0) { if (favs.Count >= 100) throw new DeckException("Caben 100 favoritos"); favs.Insert(0, v); } }
                else if (what == "olvidar") { if (f >= 0) favs.RemoveAt(f); }
                else throw new DeckException("Orden desconocida");
            }
            if (what != "tocar")
                try
                {
                    string tmp = FileName + ".tmp"; File.WriteAllText(tmp, Json.Write(All()), new UTF8Encoding(false));
                    if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
                }
                catch (Exception e) { list = oldList; favs = oldFavs; Program.Log("No se pudo guardar youtube.json: " + e.Message); throw new DeckException("No se pudo guardar en el PC"); }
        }
        if (open != "") TubeSearch.Play(open);
        return State();
    }
}

// Botones sueltos para el reproductor: saltar, volver al principio y las teclas de YouTube.
static class Player
{
    public static void Check(string v)
    {
        if (v == "" || v == "buscar" || v == "lista" || v == "favoritos" || v == "inicio" || v == "alfin" || v == "completa" || v == "subtitulos" || v == "cine" || v == "lento" || v == "rapido") return;
        var p = v.Split(':'); int n;
        if (p.Length != 2 || (p[0] != "atras" && p[0] != "adelante") || !int.TryParse(p[1], out n) || n < 1 || n > 3600) throw new DeckException("elige qué hacer con el vídeo");
    }

    // Devuelve lo que se dice en el teléfono.
    public static string Do(string v)
    {
        Check(v);
        if (v == "inicio") { Media.Seek(0); return "Desde el principio"; }
        if (v == "alfin") { Media.StopIn(-1); return "Parará al terminar"; }
        if (v.IndexOf(':') < 0) { Tube.Do(v); return "Hecho"; }
        int n = int.Parse(v.Split(':')[1]);
        Media.Jump(v[1] == 't' ? -n : n);
        return "Hecho";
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

// Imágenes propias para los botones. Cada una se guarda con la huella de su contenido como nombre.
static class Images
{
    static readonly string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "imagenes");
    const string Head = "data:image/png;base64,";

    static string FileOf(string name)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[0-9a-f]{16}\\z")) throw new DeckException("Esa imagen no existe");
        return Path.Combine(Dir, name + ".png");
    }

    public static string Get(string name)
    {
        string f = FileOf(name);
        return File.Exists(f) ? Head + Convert.ToBase64String(File.ReadAllBytes(f)) : "";
    }

    public static string Add(string url)
    {
        try
        {
            if (!url.StartsWith(Head)) throw new FormatException();
            byte[] data = Convert.FromBase64String(url.Substring(Head.Length));
            using (var ms = new MemoryStream(data))
            using (var img = Dr.Image.FromStream(ms))
                if (img.RawFormat.Guid != Dr.Imaging.ImageFormat.Png.Guid || img.Width > 512 || img.Height > 512) throw new FormatException();
            string name;
            using (var h = SHA256.Create()) name = BitConverter.ToString(h.ComputeHash(data), 0, 8).Replace("-", "").ToLowerInvariant();
            Directory.CreateDirectory(Dir);
            if (!File.Exists(FileOf(name))) File.WriteAllBytes(FileOf(name), data);
            return name;
        }
        catch (FormatException) { throw new DeckException("Esa imagen no es válida"); }
        catch (ArgumentException) { throw new DeckException("Esa imagen no es válida"); }
        catch (UnauthorizedAccessException) { throw new DeckException("MiDeck no puede guardar en su carpeta"); }
    }
}

// Vídeo negro y en silencio de diez segundos. Mientras se reproduce, el navegador no deja que el teléfono apague la pantalla.
static class Still
{
    static byte[] film;
    const string Packed =
        "H4sIAAAAAAACA+2dW2xU1xWG9xlsYzBJ3BRSBLQxVkFpVCi3upKbJgRTiUQqRWoaOY0bZBgTW/ENz9gECDBNX1AUIqE0TiQEiqyWWFUpCaoAJb1YQNQ0AokiSqW2D3PmoqblIoqq+AFhd489hB37Z7KdAfX2jTKe44Pn9p1/77P+tdbZMcbM" +
        "3BDf3NnWuWyJsTf7uLgl1tFmN+/r7m6JNrxRfnXJSytK+xub7nx/6iu9dv+0xYsWLlq4pGbpIvtogtS7bdHGuBm9Vdp7ZEruZ03T0ZK7hoc+vPDr0prp76159TNffvdPj3Y+eP+PE4lNywbMpJqqjjkHvj+8fFfC/HPWhy9MueNLJ6Kb354z" +
        "8vxFuXdpTFZXDA+de/FNM+mn7t4V03YMnfvJGhP8wd27Tu59/qO9cyuDD74xe3jAcPvotmgLVASVRDdYFJZOsAgsUGEMMYaKw7INKkosPWBRWLrAIrDEoMJ5CLEUJZbtYFFYtriWuk8a7WNyb0rtDSNybzVWvdBB2AQVKU2wgIUxVJRYngUL" +
        "7ssXC/E0NsMby0aoYDO8sZDXUVg2Q0WJhVhOYtnoWmpZKQ9lpTx8Xu6VZj88hlUnRJqwNONgAYsvluegosSyAywKC1V1IkdvsZAbVVjIdkmxUCiVWDg9E/gTtBSHpcu11LJSnpKV8lS13CvNfmodVr3QQWB6l9IkGJBYCKg563mLhbyOwoL5" +
        "Qiz+WKgfKyyUj7EZ/li2gkVgoddAioVEusTS7VpqWSlPyUp5SrbFp6TZT0ew6ozYCUuTDIYesWARWGiakmIBi8LCRdlYdWxGcVhId0mxgEVioaqusDDhch7yx+I2wKdlpTwtK+Vp2RaflmY/3YdVZ8ROWJokqBUWnLoUC3kdQiRvLFBBLP5Y" +
        "aGNSWEh3SbFQEZRY6JDkPOQtFhbYUVhirqOWhfK0LJRnZFd8Rnr9zAqcekFpUvqSWGg2UFgQC2LBfREi3QaxUD6WWCiUKizE04iF81BxWKjRSbFQo1NYtrqWWhbKM7JQnpFd8Rlp9jMprHpBaXLZF1i8sRALSLGQtpdYqAgqLIhFioVCqcRC" +
        "ww5jiDFUFBZ6DYhwwVIcFvdS9ayslGdlpTwru+Kz0uxn+d+qF5Ym69YQIvmPWKgosVDkwap7YyHdJcVCw47EgloUFsQixUJ3l8LC2ZmZBT9UHJbRBeAr7c/apqOR4ODQ4NkjJw9dmlx9uKJ/sG/f/LV13fOCPb0nLtYmTP3+U6uv7D3T19ww" +
        "YBYcrykv2T2jon3p+WtJx5YnpbFPSmOfZGH4wpKlawj74Y2FxLUUCz1mTC3eWOi8QyzeWMiZSrFg4XFl3lgQixQL+R6JhYSPwrLFtdSyBT4pW+CTsgU+Ka93D1kYvrA0yS4xkXljIZ6WYiGvI7GQ2FFYyOtg1b2xkNdBLP5YSOxg1b3FQl5H" +
        "YkEtCsvH/nfrslIeykp5KFvgQ2n2QxaGLyxNskhMZN5YyOtIsZDXUViIp6VYyOtILOR1FBbyOlh1fywkdjgPeYuFvI7EwjXscgy5llpWykNZKU/J691T0uynWBkeTzpxLKxnI8XClf0SC8v8KCys9S3FQrpLYkEtCgs1HoIW3FdxWEgCSrGA" +
        "hTHkP4ZcSy0r5SlZKU/JtviUNPspVobHZmDVb5FYKB+TwfDGwkkPsfhjoZqhsOBJpVjIYJDBYAwxhm49FpqMpVh6HEudlpXytKyUp2VbfFqa/TQrwxc+CATU2AxvsVARxGZ4YyGvI8VCAzyRozcWJlyCFn8sXC6hsEBFioXrAhQWriGRYnGr" +
        "6mlZKU/LSnlatsVnpNnP3DD7c6s4CCpy7ATLOCxkYqVYaDaQWCiUKizEAtgMfyzESAoL6S4mXG8snJ1vEuGChfOQJxbyOlIs7grwGVkpz8hKeUa2xWek2c8co6pe8CCgTYWFaoYUC+VjbIY3Fq4+lmLBfSksXDlJPM0YKg4LCQzGkD8W2pgU" +
        "FqhIsWxzLbWslGdlpTwr2+KzLCCHKcdQ3CKx0FYAFm8s1M+ZcL2xQEWKheQwY8gbC7lhTLk/FlI4BC3eYnHXes/KSnl2TKW80v6sbTpaUvabocGzR04eujS5+nBF/2Dfvvlr67rnBXt6T1ysTZj6/adWX9l7pq+5YcAsOF5TXrJ7RkX70vPX" +
        "ks4rJ6WxT2LsP+GQgUVgoZlKioW1CRUWKoVSLPRpMuF6Y2GZH6JvfyzUxBQWehAQiz8W1IKx/1TGPimNfVK2wCdlC3xSXu+eZGX4wgeBarPCQlVVioWAGrHgSYvDQv1QYaF+yNnZHwsXaCksUJFi4fQssZBJV1io0WmxOJY6lC3woayUh/J6" +
        "91Ca/ZCV4QseBOqkUppUM5jeGUPFiYVmA2wGNqM4sdDqK7FwFYHCQtDCGPLHQtkFq+4tFne5uVBWykNZKQ/l9e4pafZT1Vj1QgeB7iAtTbAoLKhFYaGVjFiAqaU4LJgvKRamFomFhh1shrdYSBkrLDR3MbP4Y9nhWmpZKU/JSnlKtsWnpNlP" +
        "sTJ8wYOANKU0ycRi1b2xYL4QC+6rOCzkdaRYmFoUFvI6zCy4r+KwkNeRYiGvI7HEXUstK+VpWSlPy7b4tDT76XVYdaz6hKXJpZOc9byxkNfBquO+isOCWHBf3ljI6zCz+GMhsaOwMLMQ4fpj2exaalkpT8tKeVq2xael2c9EsOqFDgJZJClN" +
        "2oOYyLyxkNdBLN5YyOtIsXCtOmPIGwueVIqFlWQkFi7hV1hYYEeKhXU8JZaNrqWWlfKMrJRnZFt8hgXkCuJGhFKElHMkFqIhfJa3WMj3KSxQkWJhDDGGMBSY8tuAhUqxwkKqgvOQP5aYa6llpTwjK+UZWSnPyrb4LAvIFTwI1C3wpN5YSGAg" +
        "FrAwhm6DWOhexn15YyGexmb4Y6HVncDfWyzkdRQWt9M9KwvlWVkoz47piq+0P2ubjkaCg0ODZ4+cPHRpcvXhiv7Bvn3z19Z1zwv29J64WJsw9ftPrb6y90xfc8OAWXC8prxk94yK9qXnryWdV07i6wsLmTiTkwEBVXFi4SoKsHhjodVZioWL" +
        "SyQWavAyzoSKEguZVImF5JjCQg1eioXTswz8XUstjX1SGvukvNw9KYv4SRaGJ0T6FFhIxTG9EwsUh4WAWp71oKLEQl4H9+WNBbFIsVBfUFgoNhP4+2Ph8mGFpcu11LIDPpQd8KG83D2UZj9kYfjC0iRtL7EQUMsRCxUlFjIYjCFvLLQxSbGA" +
        "RWLhGm6sOjajKCxku6RYwCKxUFWXE65rqWWlPJSV8pBKeWG5cSaTWDbOrQKLCHs6oTJeLCSdsd/eWMjVEPZ4Y4EKYvHHQmuSwrLNmLsibR0dPfaX1rae5mhu71/rH2vJ3Y352UpT9s6wCUzuvxu3YMzLjPl9eeE3nWRM6bJ4V+Mzdrsh/szI" +
        "ewY33jP/amVv9497psf7Brkfl3O/lZxui7Y02o2qtujY71X7mok8cvm7J0aetqA52tp1/TV6WqJN7ms+bn/vWNXYHm1tyv1Nyda2lvYNdmN6T9voB3f+9ovR0X+bE+1q2uB8xGndXa1Vo9slX4/F17Xa7Zdj8VjU+ZsfNvasX3yTr5n7UpfN" +
        "Krux6vqOqQ8/XldV12Hf8GkNeebwcO6r2VetC761/I7h0NzztH185fU12wdW2oP+ugnODjzQ+UIiMCXNlx5I5J4Si8djzkfotYfqA/vYaT/q+vz+8vy/leYfp+aY5LcrnP13O/s/6+yf5eyf7ey/d1QXue1Iq32/Lc5X6c0f2nv+y+4r+cz/" +
        "8Z/5xVh8fUdeZzkNrjGmcp7dPG3MV7Ya89B8Y1b/3pin7Ha73d5mt3c9Z8zeh+zc+HdjfvmKMSetNv983pjzVqdXH7ZD84IJZv3ABPd/zwS1pSZ45E0TPPGkCVrKTPDsWybY2WCCV/9hgjf2mOBI3AS/vdcE597PzVNW99fH3/UxstDen7T3" +
        "ncZMmVFgzoyMzpnvDI+bHic0V5e/dfM5c/RcoObMWEd3u/sq37G/R2/MmeUN+TmzMjY6Z05gviyvys+X0THz5WNtncsax32liMkt+ZD7qCNnt6ZYdATopEQikTu6JfZx+vIZZqZ9zqaRe6ndE7m7siyIjJ8Ag4Ojx8HMXD9u/8jtPmdijOQ/" +
        "x53OhFYxul12+uMTWu75gRVf8Ln8/ZO2b9ff/q+8x//jd4Yr3xmufOd/w3uMC5qsSah82cYMD9qg6W82aPqRMd+2AdJTdrvdbm+32y/Z8+PeA8YcqDfmVzbQP/lzY/7yhDEX7An26kETVKw0wezP26DpPRs0xUzw6Bds0PQ7GzTZAGmzDZB2" +
        "/sIEr601Qf/XbNCUskHTLhP8cZp97292R+O5OOCrbU3x6/HAXDc4sQFN11hzVN5iPUbusd6GVP8CXQQ/FwfyAQA=";

    public static byte[] Get(string path)
    {
        if (path != "/quieto.mp4") return null;
        if (film == null)
            using (var z = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(Packed)), System.IO.Compression.CompressionMode.Decompress))
            using (var ms = new MemoryStream()) { z.CopyTo(ms); film = ms.ToArray(); }
        return film;
    }
}

// Icono de MiDeck para la pantalla de inicio del teléfono. No lleva datos privados, así que no pide PIN.
// Tu marca: nombre, logo y color que se ven en el teléfono. Se guarda en "marca" de config.json.
static class Brand
{
    static Dictionary<string, object> Now { get { return Json.Obj(Program.Config, "marca"); } }
    static bool IsLogo(string v) { return System.Text.RegularExpressions.Regex.IsMatch(v, "^[0-9a-f]{16}\\z"); }

    public static void Check(Dictionary<string, object> c)
    {
        if (c == null) return;
        string logo = Json.Str(c, "logo"), color = Json.Str(c, "color");
        if (Json.Str(c, "nombre").Length > 30) throw new DeckException("Tu marca: el nombre puede tener 30 letras como mucho");
        if (logo != "" && !IsLogo(logo) || color != "" && !System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{6}\\z")) throw new DeckException("Tu marca: elige otra vez el logo o el color");
    }

    // Lo que recibe el teléfono, o null si no hay marca.
    public static object ForPhone()
    {
        string name = Json.Str(Now, "nombre").Trim(), logo = Json.Str(Now, "logo"), color = Json.Str(Now, "color");
        if (name == "" && logo == "" && color == "") return null;
        return new Dictionary<string, object> { { "nombre", name }, { "color", color }, { "logo", logo == "" ? "" : Images.Get(logo) } };
    }

    // El icono de la pantalla de inicio se pide sin PIN: solo lleva la marca si se eligió en el editor.
    static bool Home { get { return Json.Str(Now, "icono") == "True"; } }
    public static string HomeName { get { string n = Home ? Json.Str(Now, "nombre").Trim() : ""; return n == "" ? "MiDeck" : n; } }
    public static string HomeLogo { get { string l = Home ? Json.Str(Now, "logo") : ""; return l != "" && IsLogo(l) ? l : ""; } }
}

static class HomeIcon
{
    static readonly int[] Sizes = { 70, 144, 150, 180, 192, 310, 512 };
    static readonly Dictionary<int, byte[]> made = new Dictionary<int, byte[]>();

    public static string Manifest { get { string n = Json.Write(Brand.HomeName); return "{\"name\":" + n + ",\"short_name\":" + n + "," + Rest; } }
    const string Rest = "\"lang\":\"es\",\"start_url\":\"/\",\"scope\":\"/\",\"display\":\"fullscreen\",\"background_color\":\"#000000\",\"theme_color\":\"#000000\",\"icons\":[" +
        "{\"src\":\"/icono-192.png\",\"sizes\":\"192x192\",\"type\":\"image/png\",\"purpose\":\"any\"},{\"src\":\"/icono-512.png\",\"sizes\":\"512x512\",\"type\":\"image/png\",\"purpose\":\"any\"},{\"src\":\"/icono-512.png\",\"sizes\":\"512x512\",\"type\":\"image/png\",\"purpose\":\"maskable\"}]}";

    // Imagen para una ruta como /icono-192.png, o null si no existe ese tamaño.
    public static byte[] Get(string path)
    {
        int n;
        if (!path.StartsWith("/icono-") || !path.EndsWith(".png") || !int.TryParse(path.Substring(7, path.Length - 11), out n) || Array.IndexOf(Sizes, n) < 0) return null;
        string logo = Brand.HomeLogo;
        lock (made)
        {
            if (logo != drawn) { made.Clear(); drawn = logo; }
            byte[] b;
            if (!made.TryGetValue(n, out b)) made[n] = b = DrawLogo(n, logo) ?? Draw(n);
            return b;
        }
    }

    static string drawn = "";
    static byte[] DrawLogo(int n, string logo)
    {
        try
        {
            string png = logo == "" ? "" : Images.Get(logo); if (png == "") return null;
            using (var from = new MemoryStream(Convert.FromBase64String(png.Substring(png.IndexOf(',') + 1))))
            using (var img = Dr.Image.FromStream(from))
            using (var bmp = new Dr.Bitmap(n, n))
            using (var g = Dr.Graphics.FromImage(bmp))
            using (var ms = new MemoryStream())
            {
                g.InterpolationMode = Dr.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.Clear(Dr.Color.FromArgb(0x11, 0x13, 0x17));
                // Con la diagonal en el 78 % cabe entero en el círculo que recorta Android.
                double k = n * .78 / Math.Sqrt((double)img.Width * img.Width + (double)img.Height * img.Height); float w = (float)(img.Width * k), h = (float)(img.Height * k);
                g.DrawImage(img, (n - w) / 2, (n - h) / 2, w, h);
                bmp.Save(ms, Dr.Imaging.ImageFormat.Png);
                return ms.ToArray();
            }
        }
        catch (Exception) { return null; }
    }

    // Los cuatro cuadros quedan dentro del círculo que Android puede recortar.
    static byte[] Draw(int n)
    {
        using (var bmp = new Dr.Bitmap(n, n))
        using (var g = Dr.Graphics.FromImage(bmp))
        using (var ms = new MemoryStream())
        {
            g.SmoothingMode = Dr.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Dr.Color.FromArgb(0x11, 0x13, 0x17));
            string[] colors = { "#ff4d5e", "#f5b83d", "#3ecf8e", "#4da3ff" };
            float side = n * .25f, d = n * .13f;
            for (int i = 0; i < 4; i++)
            {
                float x = n * (i % 2 == 0 ? .22f : .53f), y = n * (i < 2 ? .22f : .53f);
                using (var p = new Dr.Drawing2D.GraphicsPath())
                using (var brush = new Dr.SolidBrush(Dr.ColorTranslator.FromHtml(colors[i])))
                {
                    p.AddArc(x, y, d, d, 180, 90);
                    p.AddArc(x + side - d, y, d, d, 270, 90);
                    p.AddArc(x + side - d, y + side - d, d, d, 0, 90);
                    p.AddArc(x, y + side - d, d, d, 90, 90);
                    p.CloseFigure();
                    g.FillPath(brush, p);
                }
            }
            bmp.Save(ms, Dr.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
    }
}

// Datos que muestran los botones de información. "Alto" los pinta en rojo.
static class Info
{
    public class Value { public string Text = "—", Detail = ""; public bool High; }
    class Weather { public Value Last = new Value { Text = "…", Detail = "Consultando el clima" }; public DateTime Next, Good; public bool Busy; }

    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint n, out IntPtr dev);
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr dev, int sensor, out uint t);
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetUtilizationRates(IntPtr dev, out Rates r);
    [StructLayout(LayoutKind.Sequential)] struct Rates { public uint Gpu, Memory; }

    static readonly System.Globalization.CultureInfo Spanish = new System.Globalization.CultureInfo("es-ES"), Neutral = System.Globalization.CultureInfo.InvariantCulture;
    static readonly object gate = new object();
    static readonly Dictionary<string, Weather> places = new Dictionary<string, Weather>();
    static IntPtr gpu;
    static int ready; // 0 sin probar, 1 funciona, -1 no hay gráfica NVIDIA
    static uint temp, use;
    static DateTime gpuAt;

    static string Arg(string v) { int k = v.IndexOf(':'); return k < 0 ? "" : v.Substring(k + 1); }
    static bool Date(string s, out DateTime d) { return DateTime.TryParseExact(s, "yyyy-MM-dd", Neutral, System.Globalization.DateTimeStyles.None, out d); }

    static bool Place(string s, out double lat, out double lon, out string name)
    {
        var p = s.Split(new[] { ',' }, 3);
        lat = lon = 0; name = p.Length == 3 ? p[2].Trim() : "";
        var n = System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint;
        return name != "" && double.TryParse(p[0], n, Neutral, out lat) && double.TryParse(p[1], n, Neutral, out lon) && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180;
    }

    public static void Check(string v)
    {
        DateTime d; double a, b; string n;
        if (v == "cpu" || v == "ram" || v == "gpu" || v == "gpuuso") return;
        if (v.StartsWith("disco:")) { if (v.Length == 7 && char.ToUpperInvariant(v[6]) >= 'A' && char.ToUpperInvariant(v[6]) <= 'Z') return; throw new DeckException("falta el disco"); }
        if (v.StartsWith("fecha:")) { if (Date(Arg(v), out d)) return; throw new DeckException("falta la fecha"); }
        if (v.StartsWith("clima:")) { if (Place(Arg(v), out a, out b, out n)) return; throw new DeckException("falta elegir la ciudad"); }
        throw new DeckException("falta elegir qué información mostrar");
    }

    public static Value Get(string v)
    {
        try
        {
            if (v == "cpu") return Percent(Sys.Cpu, "Uso del procesador");
            if (v == "ram") return Percent(Sys.Ram(), "Memoria en uso");
            if (v == "gpu" || v == "gpuuso") return Gpu(v == "gpu");
            if (v.StartsWith("disco:")) return Disk(char.ToUpperInvariant(v[6]));
            DateTime d;
            if (v.StartsWith("fecha:") && Date(Arg(v), out d))
            {
                int n = (d - DateTime.Today).Days;
                string when = d.ToString("d 'de' MMMM 'de' yyyy", Spanish);
                return new Value { Text = n == 0 ? "¡Hoy!" : n == 1 ? "1 día" : n > 1 ? n + " días" : "Hace " + -n + " d", Detail = n == 0 ? "Es hoy, " + when : when };
            }
            if (v.StartsWith("clima:")) return Sky(Arg(v));
        }
        catch (Exception) { }
        return new Value { Detail = "No se puede leer este dato" };
    }

    static Value Percent(int n, string what) { return new Value { Text = n + " %", Detail = what + ": " + n + " %", High = n >= 90 }; }

    static Value Gpu(bool heat)
    {
        lock (gate)
        {
            if (ready == 0)
            {
                ready = -1;
                try { if (nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out gpu) == 0) ready = 1; }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            }
            if (ready < 0) return new Value { Detail = "Solo funciona con gráficas NVIDIA" };
            if (DateTime.UtcNow - gpuAt > TimeSpan.FromSeconds(1.5))
            {
                Rates r;
                if (nvmlDeviceGetTemperature(gpu, 0, out temp) != 0) return new Value { Detail = "La gráfica no responde" };
                use = nvmlDeviceGetUtilizationRates(gpu, out r) == 0 ? r.Gpu : 0;
                gpuAt = DateTime.UtcNow;
            }
            return new Value { Text = heat ? temp + " °C" : use + " %", Detail = "Gráfica: " + temp + " °C, " + use + " % de uso", High = heat && temp >= 85 };
        }
    }

    static string Size(double bytes)
    {
        double gb = bytes / (1L << 30);
        return gb >= 1000 ? (gb / 1024).ToString("0.0", Spanish) + " TB" : gb.ToString("0", Spanish) + " GB";
    }

    static Value Disk(char c)
    {
        var d = new DriveInfo(c.ToString());
        if (!d.IsReady) return new Value { Detail = "El disco " + c + " no está disponible" };
        return new Value { Text = Size(d.AvailableFreeSpace), Detail = "Disco " + c + ": " + Size(d.AvailableFreeSpace) + " libres de " + Size(d.TotalSize), High = d.AvailableFreeSpace < d.TotalSize / 10 };
    }

    // El clima se pide a Open-Meteo cada media hora, solo mientras un teléfono lo muestra.
    static Value Sky(string place)
    {
        lock (gate)
        {
            Weather w;
            if (!places.TryGetValue(place, out w)) { if (places.Count > 50) places.Clear(); places[place] = w = new Weather(); }
            if (!w.Busy && DateTime.UtcNow >= w.Next) { w.Busy = true; ThreadPool.QueueUserWorkItem(delegate { Fetch(place, w); }); }
            return w.Last;
        }
    }

    static void Fetch(string place, Weather w)
    {
        Value got = null;
        try
        {
            double lat, lon; string name;
            if (Place(place, out lat, out lon, out name))
                using (var c = Updates.Client())
                {
                    var now = Json.Obj(Json.Parse(c.DownloadString("https://api.open-meteo.com/v1/forecast?current=temperature_2m,weather_code&latitude=" + lat.ToString("0.00", Neutral) + "&longitude=" + lon.ToString("0.00", Neutral))), "current");
                    int t = (int)Math.Round(Convert.ToDouble(now["temperature_2m"], Neutral), MidpointRounding.AwayFromZero);
                    got = new Value { Text = t + " °C", Detail = name + ": " + Words(Convert.ToInt32(now["weather_code"], Neutral)) + ", " + t + " °C" };
                }
        }
        catch (Exception) { }
        lock (gate)
        {
            w.Busy = false;
            w.Next = DateTime.UtcNow.AddMinutes(got == null ? 3 : 30);
            if (got != null) { w.Last = got; w.Good = DateTime.UtcNow; }
            else if (DateTime.UtcNow - w.Good > TimeSpan.FromHours(3)) w.Last = new Value { Detail = "No se pudo consultar el clima" };
        }
    }

    static string Words(int c)
    {
        return c == 0 ? "despejado" : c <= 2 ? "algo nublado" : c == 3 ? "nublado" : c <= 48 ? "niebla" : c <= 57 ? "llovizna" : c <= 67 ? "lluvia" : c <= 77 ? "nieve" : c <= 82 ? "chubascos" : c <= 86 ? "chubascos de nieve" : "tormenta";
    }

    // Ciudades que coinciden con un nombre, para elegir una en el editor.
    public static List<object> Cities(string name)
    {
        name = name.Trim();
        if (name.Length < 2 || name.Length > 60) throw new DeckException("Escribe el nombre de la ciudad");
        var res = new List<object>();
        try
        {
            object v;
            using (var c = Updates.Client())
                if (!Json.Parse(c.DownloadString("https://geocoding-api.open-meteo.com/v1/search?count=6&language=es&format=json&name=" + Uri.EscapeDataString(name))).TryGetValue("results", out v)) return res;
            foreach (var o in (System.Collections.IEnumerable)v)
            {
                var d = o as Dictionary<string, object>;
                string city = Json.Str(d, "name").Replace(',', ' ');
                var where = new List<string> { city };
                foreach (var k in new[] { "admin1", "country" }) if (Json.Str(d, k) != "") where.Add(Json.Str(d, k));
                res.Add(new Dictionary<string, object> { { "nombre", city }, { "sitio", string.Join(", ", where) },
                    { "valor", "clima:" + Convert.ToDouble(d["latitude"], Neutral).ToString("0.00", Neutral) + "," + Convert.ToDouble(d["longitude"], Neutral).ToString("0.00", Neutral) + "," + city } });
            }
            return res;
        }
        catch (Exception) { throw new DeckException("No se pudo buscar la ciudad. Comprueba tu conexión."); }
    }

    public static List<string> Disks()
    {
        var res = new List<string>();
        foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed) res.Add(d.Name.Substring(0, 1));
        return res;
    }
}

// Graba lo que se teclea para crear una macro. Solo se inicia desde el editor, siempre con un aviso a la vista,
// dura un minuto como mucho y no guarda nada en el disco: los pasos van al editor.
static class Recorder
{
    delegate IntPtr Proc(int n, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr m, uint t);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    [DllImport("user32.dll")] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder sb, int size, uint flags, IntPtr layout);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, IntPtr pid);
    [DllImport("user32.dll")] static extern short GetKeyState(int vk);

    const int Most = 30;
    static readonly object gate = new object();
    static readonly Proc proc = Hook; // si se recoge, Windows llamaría a una función que ya no existe
    static readonly List<string> steps = new List<string>();
    static readonly HashSet<int> down = new HashSet<int>();
    static IntPtr hook;
    static RecordForm form;
    static bool active, canceled, winAlone;
    static string text = "";
    static char dead;
    static int skipped;
    static DateTime began, last, polled;

    public static void Start()
    {
        lock (gate)
        {
            if (active) throw new DeckException("Ya hay una grabación en marcha");
            active = true; canceled = false; steps.Clear(); down.Clear(); text = ""; dead = '\0'; skipped = 0;
            began = polled = last = DateTime.UtcNow;
        }
        Window.Do(delegate
        {
            hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) { lock (gate) { active = false; canceled = true; } return; }
            form = new RecordForm();
            form.Show();
        });
    }

    public static void Stop(bool cancel)
    {
        Window.Do(delegate
        {
            if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
            if (form != null) { var f = form; form = null; f.Close(); f.Dispose(); }
            lock (gate)
            {
                if (!active) return;
                Flush();
                if (cancel) { steps.Clear(); canceled = true; }
                Tidy();
                active = false;
            }
        });
    }

    public static Dictionary<string, object> State()
    {
        lock (gate)
        {
            polled = DateTime.UtcNow;
            return new Dictionary<string, object> { { "activo", active }, { "cancelado", canceled }, { "cuenta", Count() }, { "omitidas", skipped }, { "pasos", active ? new List<string>() : new List<string>(steps) } };
        }
    }

    public static int Count() { lock (gate) return steps.FindAll(s => !s.StartsWith("esperar:")).Count + (text == "" ? 0 : 1); }

    // Se para solo al minuto, al llegar al máximo de pasos o si se cierra el editor.
    public static void Tick()
    {
        bool end, lost;
        lock (gate) { end = DateTime.UtcNow - began > TimeSpan.FromSeconds(60) || steps.Count >= Most; lost = DateTime.UtcNow - polled > TimeSpan.FromSeconds(10); }
        if (end || lost) Stop(lost);
    }

    static void Flush() { if (text != "") { steps.Add("texto:" + text); text = ""; } dead = '\0'; }

    // Quita el cambio de ventana inicial y ajusta las esperas al máximo de 6 segundos.
    static void Tidy()
    {
        while (steps.Count > 0 && (steps[0] == "teclas:Alt+Tab" || steps[0].StartsWith("esperar:"))) steps.RemoveAt(0);
        if (steps.Count > Most) steps.RemoveRange(Most, steps.Count - Most);
        while (steps.Count > 0 && steps[steps.Count - 1].StartsWith("esperar:")) steps.RemoveAt(steps.Count - 1);
        int sum = 0;
        foreach (var s in steps) if (s.StartsWith("esperar:")) sum += int.Parse(s.Substring(8));
        if (sum > Macros.MostWait) for (int i = 0; i < steps.Count; i++) if (steps[i].StartsWith("esperar:")) steps[i] = "esperar:" + (long)int.Parse(steps[i].Substring(8)) * Macros.MostWait / sum;
    }

    static IntPtr Hook(int n, IntPtr w, IntPtr l)
    {
        if (n >= 0)
            try
            {
                int vk = Marshal.ReadInt32(l), scan = Marshal.ReadInt32(l, 4), flags = Marshal.ReadInt32(l, 8), m = (int)w;
                bool typed = (flags & 0x10) != 0; // en pruebas, solo teclas simuladas
#if !PRUEBA
                typed = (flags & 0x10) == 0; // lo que envían MiDeck u otros programas no se graba
#endif
                if (typed) lock (gate) if (active) { if (m == 0x100 || m == 0x104) Down(vk, scan); else Up(vk, scan); }
            }
            catch (Exception) { }
        return CallNextHookEx(IntPtr.Zero, n, w, l);
    }

    static bool Is(params int[] vks) { foreach (int v in vks) if (down.Contains(v)) return true; return false; }

    static void Up(int vk, int scan)
    {
        down.Remove(vk);
        if ((vk == 0x5B || vk == 0x5C) && winAlone) { winAlone = false; Step("teclas:Win"); }
    }

    static void Step(string s)
    {
        Flush();
        Wait();
        steps.Add(s);
        last = DateTime.UtcNow;
    }

    static void Wait()
    {
        int ms = (int)Math.Min(1500, (DateTime.UtcNow - last).TotalMilliseconds) / 100 * 100;
        if (ms >= 400 && steps.Count > 0) steps.Add("esperar:" + ms);
    }

    static void Down(int vk, int scan)
    {
        if (vk == 0xA2 && scan == 0x21D) return; // Ctrl falso que acompaña a AltGr
        bool repeat = !down.Add(vk);
        if (vk == 0x5B || vk == 0x5C) { if (!repeat) winAlone = true; return; }
        winAlone = false;
        if (vk >= 0xA0 && vk <= 0xA5 || vk >= 0x10 && vk <= 0x12 || vk == 0x14 || vk == 0x90) return;
        bool shift = Is(0x10, 0xA0, 0xA1), ctrl = Is(0x11, 0xA2, 0xA3), alt = Is(0x12, 0xA4), gr = Is(0xA5), win = Is(0x5B, 0x5C);
        if (!ctrl && !alt && !win)
        {
            if (vk == 0x08 && text != "") { text = text.Substring(0, text.Length - 1); last = DateTime.UtcNow; return; }
            string c = Char(vk, scan, shift, gr);
            if (c != null)
            {
                if (c == "") return; // tilde a la espera de su letra
                if (text == "") Wait();
                text += c; last = DateTime.UtcNow;
                return;
            }
        }
        if (repeat && (ctrl || alt || win)) return;
        string name = Keys.NameOf(vk);
        if (name == null) { skipped++; return; }
        Step("teclas:" + (ctrl ? "Ctrl+" : "") + (shift ? "Shift+" : "") + (alt || gr ? "Alt+" : "") + (win ? "Win+" : "") + name);
    }

    // Texto que escribe una tecla con el teclado actual. null si no escribe nada; "" si es una tilde suelta.
    static string Char(int vk, int scan, bool shift, bool gr)
    {
        var state = new byte[256];
        if (shift) state[0x10] = 0x80;
        if (gr) state[0x11] = state[0x12] = 0x80;
        if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 1;
        if (vk >= 0x60 && vk <= 0x6F) state[0x90] = 1;
        var sb = new StringBuilder(8);
        // El 4 evita que esta consulta cambie las tildes que el usuario está escribiendo.
        int n = ToUnicodeEx((uint)vk, (uint)scan, state, sb, 8, 4, GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero)));
        if (n == 0) return null;
        char c = sb.Length > 0 ? sb[0] : '\0';
        if (n < 0) { dead = c; return ""; }
        if (c < ' ' || c == 127) return null;
        string s = sb.ToString(0, Math.Min(n, sb.Length));
        if (dead == '\0') return s;
        int k = "´`^¨~".IndexOf(dead);
        string both = k < 0 ? "" : (s + "\u0301\u0300\u0302\u0308\u0303"[k]).Normalize(NormalizationForm.FormC), alone = dead.ToString();
        dead = '\0';
        return both.Length == 1 ? both : c == ' ' ? alone : alone + s;
    }
}

// Teléfonos autorizados. Cada uno crea una clave propia al azar; aquí solo se guarda su huella.
// Sonidos de los botones. Se copian en la carpeta "sonidos", con su huella como nombre.
// El valor de un botón es "archivo:volumen:nombre original", o "parar" para callarlos todos.
static class Sounds
{
    public const int Max = 20 << 20;
    static readonly string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sonidos");
    static readonly string[] Kinds = { "mp3", "wav", "wma" };
    static readonly System.Collections.Concurrent.BlockingCollection<Action> jobs = new System.Collections.Concurrent.BlockingCollection<Action>();
    // Cada sonido abierto y el estado que da Windows mientras suena (el texto puede depender del idioma).
    static readonly Dictionary<string, string> playing = new Dictionary<string, string>();
    static Thread worker;
    static int count;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int mciSendString(string cmd, StringBuilder res, int size, IntPtr callback);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetShortPathName(string path, StringBuilder res, int size);

    static bool Good(string name) { return System.Text.RegularExpressions.Regex.IsMatch(name, "^[0-9a-f]{16}\\.(mp3|wav|wma)\\z"); }

    static string FileOf(string name)
    {
        string f = Path.Combine(Dir, name);
        if (!Good(name) || !File.Exists(f)) throw new DeckException("Falta el archivo de ese sonido. Elígelo otra vez en el editor.");
        return f;
    }

    static string Name(string v) { return v.Split(':')[0]; }

    static int Volume(string v)
    {
        int n;
        var p = v.Split(':');
        return p.Length > 1 && int.TryParse(p[1], out n) && n >= 0 && n <= 100 ? n : -1;
    }

    public static void Check(string v)
    {
        if (v == "parar") return;
        if (v == "") throw new DeckException("elige un archivo de sonido");
        if (!Good(Name(v)) || Volume(v) < 0) throw new DeckException("ese sonido no es válido");
    }

    // Windows exige usar cada sonido desde el mismo hilo que lo abrió.
    static void Do(Action what)
    {
        lock (jobs) if (worker == null) { worker = new Thread(Work) { IsBackground = true }; worker.SetApartmentState(ApartmentState.STA); worker.Start(); }
        Exception bad = null;
        var end = new ManualResetEvent(false);
        jobs.Add(delegate { try { what(); } catch (Exception e) { bad = e; } end.Set(); });
        if (!end.WaitOne(8000)) throw new DeckException("Windows tarda demasiado en abrir el sonido");
        if (bad != null) throw bad is DeckException ? bad : new DeckException("No se pudo reproducir el sonido: " + bad.Message);
    }

    static void Work()
    {
        while (true)
        {
            Action a;
            if (jobs.TryTake(out a, playing.Count > 0 ? 200 : -1)) a();
            string now;
            foreach (string id in new List<string>(playing.Keys)) if (!Send("status " + id + " mode", out now) || now != playing[id]) Close(id);
        }
    }

    static bool Send(string cmd) { string res; return Send(cmd, out res); }
    static bool Send(string cmd, out string res)
    {
        var sb = new StringBuilder(256);
        int e = mciSendString(cmd, sb, sb.Capacity, IntPtr.Zero);
        res = sb.ToString();
        return e == 0;
    }

    static bool Open(string file, string id)
    {
        if (file.Length > 120)
        {
            var sb = new StringBuilder(600);
            if (GetShortPathName(file, sb, sb.Capacity) > 0) file = sb.ToString();
        }
        return Send("open \"" + file + "\" type mpegvideo alias " + id);
    }

    static void Close(string id) { Send("close " + id); lock (playing) playing.Remove(id); }

    static string Id(string name) { return "s" + name.Substring(0, 16); }

    public static bool On(string v)
    {
        if (!Good(Name(v))) return false;
        lock (playing) return playing.ContainsKey(Id(Name(v)));
    }

    // Un toque lo inicia y otro lo para. Con "restart", empieza siempre desde el principio.
    public static void Play(string v, bool restart)
    {
        if (v == "parar") { Do(delegate { foreach (string id in new List<string>(playing.Keys)) Close(id); }); return; }
        string file = FileOf(Name(v)), me = Id(Name(v));
        Do(delegate
        {
            bool was = playing.ContainsKey(me);
            if (was) Close(me);
            if (was && !restart) return;
            string mode;
            if (!Open(file, me)) throw new DeckException("Windows no puede reproducir ese sonido");
            if (!Send("setaudio " + me + " volume to " + Math.Max(0, Volume(v)) * 10) || !Send("play " + me) || !Send("status " + me + " mode", out mode)) { Close(me); throw new DeckException("Windows no puede reproducir ese sonido"); }
            lock (playing) playing[me] = mode;
        });
    }

    // Guarda el archivo que manda el editor y comprueba que Windows sabe reproducirlo.
    public static Dictionary<string, object> Add(Stream s, ref int left, string kind)
    {
        if (Array.IndexOf(Kinds, kind) < 0) throw new DeckException("Usa un archivo MP3, WAV o WMA");
        if (left > Max) throw new DeckException("Ese sonido pesa demasiado. El máximo son 20 MB.");
        var data = new byte[left];
        int n = 0, k;
        while (left > 0) { if ((k = s.Read(data, n, left)) <= 0) throw new IOException("envío cortado"); n += k; left -= k; }
        string name;
        using (var h = SHA256.Create()) name = BitConverter.ToString(h.ComputeHash(data), 0, 8).Replace("-", "").ToLowerInvariant() + "." + kind;
        string file = Path.Combine(Dir, name);
        bool made = false;
        try
        {
            Directory.CreateDirectory(Dir);
            if (!File.Exists(file)) { File.WriteAllBytes(file, data); made = true; }
        }
        catch (Exception e)
        {
            if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
            throw new DeckException("MiDeck no puede guardar en su carpeta");
        }
        int ms = 0;
        try
        {
            Do(delegate
            {
                string id = "prueba" + count++, len = "";
                bool ok = Open(file, id) && Send("set " + id + " time format milliseconds") && Send("status " + id + " length", out len);
                Send("close " + id);
                if (!ok || !int.TryParse(len, out ms) || ms < 1) throw new DeckException("Windows no puede reproducir ese archivo. Prueba con un MP3 o un WAV.");
            });
        }
        catch (DeckException) { if (made) try { File.Delete(file); } catch (Exception) { } throw; }
        return new Dictionary<string, object> { { "nombre", name }, { "ms", ms } };
    }

    // Para la copia de seguridad. Se escribe a mano porque el conversor a JSON limita el tamaño.
    public static string Get(string name) { return "{\"datos\":\"" + Convert.ToBase64String(File.ReadAllBytes(FileOf(name))) + "\"}"; }

    // Al arrancar, borra las copias que ya no usa ningún botón, ni en la configuración anterior.
    public static void Clean()
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            string used = "", app = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string f in new[] { "config.json", "config.respaldo.json" }) if (File.Exists(Path.Combine(app, f))) used += File.ReadAllText(Path.Combine(app, f), Encoding.UTF8);
            used += Copies.All(); foreach (string t in Profiles.Texts()) used += t;
            foreach (string f in Directory.GetFiles(Dir))
                if (Good(Path.GetFileName(f)) && !used.Contains(Path.GetFileName(f)) && DateTime.UtcNow - File.GetCreationTimeUtc(f) > TimeSpan.FromDays(1)) File.Delete(f);
        }
        catch (Exception e) { Program.Log("Limpieza de sonidos: " + e.Message); }
    }
}

// Dispositivos de sonido: cuáles hay y cuál usa Windows. Cambiarlo afecta a todos los programas
// que siguen al predeterminado, incluidas las llamadas.
static class Endpoints
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class Policy { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out ICollection devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { void GetCount(out int n); void Item(int i, out IDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        void Activate(ref Guid iid, int ctx, IntPtr p, out IntPtr o);
        void OpenPropertyStore(int access, out IStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PropKey { public Guid Set; public int Id; }
    [StructLayout(LayoutKind.Sequential)] struct PropValue { public short Type; short a, b, c; public IntPtr P, Q; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStore { void GetCount(out int n); void GetAt(int i, out PropKey k); void GetValue(ref PropKey k, out PropValue v); }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicy
    {
        void X1(); void X2(); void X3(); void X4(); void X5(); void X6(); void X7(); void X8(); void X9(); void X10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropValue v);

    static T With<T>(Func<IEnumerator, T> f)
    {
        object e = new Enumerator();
        try { return f((IEnumerator)e); } finally { Marshal.ReleaseComObject(e); }
    }

    static string IdOf(IDevice d) { try { string id; d.GetId(out id); return id; } finally { Marshal.ReleaseComObject(d); } }

    static string Default(IEnumerator e, bool mic)
    {
        IDevice d;
        try { e.GetDefaultAudioEndpoint(mic ? 1 : 0, 0, out d); } catch (Exception) { return ""; } // no hay ninguno
        return IdOf(d);
    }

    static string NameOf(IDevice d)
    {
        IStore st; d.OpenPropertyStore(0, out st);
        try
        {
            var k = new PropKey { Set = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 }; PropValue v;
            st.GetValue(ref k, out v);
            try { return v.Type == 31 ? Marshal.PtrToStringUni(v.P) : "Dispositivo de sonido"; } finally { PropVariantClear(ref v); }
        }
        finally { Marshal.ReleaseComObject(st); }
    }

    public static List<object> List(bool mic)
    {
        return With(e =>
        {
            var res = new List<object>();
            string now = Default(e, mic);
            ICollection all; e.EnumAudioEndpoints(mic ? 1 : 0, 1, out all);
            try
            {
                int n; all.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IDevice d; all.Item(i, out d);
                    string name; try { name = NameOf(d); } catch (COMException) { Marshal.ReleaseComObject(d); continue; }
                    string id = IdOf(d);
                    res.Add(new Dictionary<string, object> { { "id", id }, { "nombre", name }, { "activo", id == now } });
                }
            }
            finally { Marshal.ReleaseComObject(all); }
            return res;
        });
    }

    static bool IsMic(string id) { return id.StartsWith("{0.0.1."); }

    public static void Check(string id)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^\\{0\\.0\\.[01]\\.0{8}\\}\\.\\{[0-9a-fA-F-]{36}\\}\\z")) throw new DeckException("elige un dispositivo de sonido");
    }

    public static bool On(string id) { try { return id != "" && With(e => Default(e, IsMic(id))) == id; } catch (COMException) { return false; } }

    public static void Use(string id)
    {
        Check(id);
        if (!List(IsMic(id)).Exists(o => (string)((Dictionary<string, object>)o)["id"] == id)) throw new DeckException("Ese dispositivo de sonido no está conectado");
#if PRUEBA
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "control.log"), "sonido " + id + "\r\n");
        if (!On(id)) return; // en las pruebas no se cambia el sonido del PC
#endif
        object p = new Policy();
        try { for (int role = 0; role < 3; role++) if (((IPolicy)p).SetDefaultEndpoint(id, role) != 0) throw new DeckException("Windows no dejó cambiar el dispositivo de sonido"); }
        finally { Marshal.ReleaseComObject(p); }
    }
}

// Brillo de los monitores por su cable (DDC/CI). Leerlo es lento: se recuerda unos segundos.
static class Bright
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Monitor { public IntPtr H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name; }
    delegate bool EnumProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, EnumProc f, IntPtr l);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] Monitor[] list);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, Monitor[] list);
    [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint low, out uint now, out uint high);
    [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint v);

    const int Least = 5; // con 0 algunos monitores quedan negros
    static readonly object gate = new object();
    static SortedDictionary<int, int> known = new SortedDictionary<int, int>();
    static DateTime until;

    static void Each(Action<int, IntPtr> f)
    {
        var all = new List<IntPtr>(); int k = 0;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, IntPtr r, IntPtr l) { all.Add(m); return true; }, IntPtr.Zero);
        foreach (var m in all)
        {
            uint n;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) || n == 0) { k++; continue; }
            var list = new Monitor[n];
            if (!GetPhysicalMonitorsFromHMONITOR(m, n, list)) { k++; continue; }
            try { foreach (var one in list) f(++k, one.H); } finally { DestroyPhysicalMonitors(n, list); }
        }
    }

    static bool Read(IntPtr h, out uint low, out uint now, out uint high)
    {
        // El monitor a veces no contesta a la primera.
        for (int i = 0; ; i++)
        {
            if (GetMonitorBrightness(h, out low, out now, out high) && high > low) return true;
            if (i == 1) return false;
            Thread.Sleep(40);
        }
    }

    public static List<object> List()
    {
        lock (gate)
        {
            if (DateTime.UtcNow > until)
            {
                var res = new SortedDictionary<int, int>();
                Each((k, h) => { uint a, b, c; if (Read(h, out a, out b, out c)) res[k] = (int)Math.Round((b - a) * 100.0 / (c - a)); });
                known = res; until = DateTime.UtcNow.AddSeconds(15);
            }
            var list = new List<object>();
            foreach (var m in known) list.Add(new Dictionary<string, object> { { "id", m.Key.ToString() }, { "nivel", m.Value } });
            return list;
        }
    }

    static volatile int quick = -1; static int asking; static DateTime askAt;

    // Último brillo conocido, sin esperar al monitor: se pregunta aparte cada 15 segundos.
    public static int Quick()
    {
        if (DateTime.UtcNow > askAt && Interlocked.Exchange(ref asking, 1) == 0)
        {
            askAt = DateTime.UtcNow.AddSeconds(15);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { List(); lock (gate) { int n = -1; foreach (var m in known) n = Math.Max(n, m.Value); quick = n; } }
                catch (Exception e) { Program.Log("Brillo: " + e.Message); }
                finally { Interlocked.Exchange(ref asking, 0); }
            });
        }
        return quick;
    }

    // which 0: todos los monitores.
    public static void Set(int which, int level)
    {
        level = Math.Max(Least, Math.Min(100, level));
        bool done = false;
        lock (gate)
        {
            Each((k, h) =>
            {
                uint a, b, c;
                if ((which != 0 && k != which) || !Read(h, out a, out b, out c)) return;
                uint v = a + (uint)Math.Round((c - a) * level / 100.0);
#if PRUEBA
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "control.log"), "brillo " + k + " " + v + "\r\n");
                if (v != b) { known[k] = level; done = true; return; } // en las pruebas no se cambia el monitor
#endif
                if (!SetMonitorBrightness(h, v)) { Thread.Sleep(40); if (!SetMonitorBrightness(h, v)) return; }
                known[k] = level; done = true;
            });
        }
        if (done) quick = level;
        if (!done) throw new DeckException("El monitor no deja cambiar el brillo desde el PC. Mira si tiene DDC/CI en su menú y actívalo");
    }
}

// Programas con alguna ventana: cuánto usan y, si se bloquean, cerrarlos a la fuerza.
static class Tasks
{
    class Use { public double Cpu = -1; public TimeSpan Total; public DateTime At; }
    static readonly object gate = new object();
    static readonly Dictionary<string, Use> last = new Dictionary<string, Use>();

    static bool Safe(string path)
    {
        string n = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        return path != "" && n != "explorer" && n != "applicationframehost" && n != "mideck" && n != "dwm" && n != "taskmgr" && n != "systemsettings";
    }

    // Todos los procesos de ese programa en esta sesión de Windows.
    static List<Process> Of(string path, Process[] all)
    {
        string n = Path.GetFileNameWithoutExtension(path);
        int me = Process.GetCurrentProcess().SessionId;
        var res = new List<Process>();
        foreach (var p in all)
            if (string.Equals(p.ProcessName, n, StringComparison.OrdinalIgnoreCase) && p.SessionId == me && string.Equals(Front.PathOf((uint)p.Id), path, StringComparison.OrdinalIgnoreCase)) res.Add(p);
        return res;
    }

    static string IdOf(string path) { return Program.Hash(path.ToLowerInvariant()); }

    public static List<object> List()
    {
        var res = new List<Dictionary<string, object>>();
        var all = Process.GetProcesses();
        try
        {
            foreach (var one in Wins.Programs())
            {
                if (!Safe(one.Key)) continue;
                long mem = 0; var total = TimeSpan.Zero; bool cpu = true;
                foreach (var p in Of(one.Key, all))
                {
                    try { mem += p.WorkingSet64; total += p.TotalProcessorTime; }
                    catch (Exception) { cpu = false; } // programa de administrador, o recién cerrado
                }
                res.Add(new Dictionary<string, object> { { "id", IdOf(one.Key) }, { "nombre", Audio.NameOf(one.Key) }, { "mem", mem / 1048576 }, { "cpu", cpu ? Share(one.Key, total) : -1 }, { "colgado", one.Value } });
            }
        }
        finally { foreach (var p in all) p.Dispose(); }
        res.Sort((a, b) => string.Compare((string)a["nombre"], (string)b["nombre"], StringComparison.CurrentCultureIgnoreCase));
        return res.ConvertAll(o => (object)o);
    }

    // Porcentaje de todo el procesador desde la lectura anterior; -1 en la primera.
    static int Share(string path, TimeSpan total)
    {
        lock (gate)
        {
            Use u; var now = DateTime.UtcNow;
            if (!last.TryGetValue(path, out u) || (now - u.At).TotalSeconds > 20) { last[path] = new Use { Total = total, At = now }; return -1; }
            double s = (now - u.At).TotalSeconds;
            if (s >= 1) { u.Cpu = Math.Max(0, Math.Min(100, (total - u.Total).TotalSeconds / s / Environment.ProcessorCount * 100)); u.Total = total; u.At = now; }
            return u.Cpu < 0 ? -1 : (int)Math.Round(u.Cpu);
        }
    }

    static string Find(string id)
    {
        foreach (var one in Wins.Programs()) if (Safe(one.Key) && IdOf(one.Key) == id) return one.Key;
        throw new DeckException("Ese programa ya no está abierto");
    }

    public static string Icon(string id) { return Icons.Get(Find(id)); }

    public static void Kill(string id)
    {
        string path = Find(id);
#if PRUEBA
        if (!Path.GetFileName(path).StartsWith("VentanaPrueba")) throw new DeckException("En las pruebas solo se cierra la ventana de prueba");
#endif
        var all = Process.GetProcesses(); int left = 0;
        try
        {
            var mine = Of(path, all);
            foreach (var p in mine) try { p.Kill(); } catch (Exception) { }
            foreach (var p in mine) try { if (!p.WaitForExit(1500)) left++; } catch (Exception) { left++; }
        }
        finally { foreach (var p in all) p.Dispose(); }
        Program.Log("Cerrado a la fuerza desde el teléfono: " + Path.GetFileName(path));
        if (left > 0) throw new DeckException("Windows no deja cerrar ese programa. Puede estar abierto como administrador");
    }
}

// Macros: una lista de pasos "tipo:detalle". Mientras corre, otro toque la para.
static class Macros
{
    public const int MostWait = 60000;
    class Job { public volatile bool Stop; public bool Late, Ended; public string Error = ""; public readonly ManualResetEvent End = new ManualResetEvent(false); }
    static readonly Dictionary<string, Job> running = new Dictionary<string, Job>();
    static int failId; static string failText = "";

    public static void Split(string s, out string kind, out string arg)
    {
        int k = s.IndexOf(':');
        kind = k < 0 ? s : s.Substring(0, k); arg = k < 0 ? "" : s.Substring(k + 1);
    }

    static List<string> Steps(object value)
    {
        var list = value as System.Collections.IEnumerable;
        if (list == null || value is string) throw new DeckException("La macro debe ser una lista de pasos");
        var res = new List<string>();
        foreach (var o in list) res.Add(o as string ?? "");
        return res;
    }

    static string NameOf(string kind)
    {
        switch (kind)
        {
            case "teclas": return "atajo"; case "abrir": return "abrir"; case "obs": case "esperarobs": return "OBS"; case "atem": return "ATEM";
            case "microfono": return "micrófono"; case "audio": return "sonido"; case "momento": return "marcar momento"; case "salida": return "dispositivo de sonido"; case "rotulo": return "rótulo"; default: return kind;
        }
    }

    static bool Pause(int ms, Func<bool> stop)
    {
        for (var end = DateTime.UtcNow.AddMilliseconds(ms); ; Thread.Sleep(Math.Max(1, Math.Min(50, (int)(end - DateTime.UtcNow).TotalMilliseconds))))
        {
            if (stop()) return false;
            if (DateTime.UtcNow >= end) return true;
        }
    }

    // Si un paso falla, los siguientes no se hacen.
    public static void Run(object value, Func<bool> stop)
    {
        var steps = Steps(value); int waited = 0;
        for (int i = 0; i < steps.Count; i++)
        {
            if (stop()) return;
            string kind, arg; Split(steps[i], out kind, out arg);
            try
            {
                int ms;
                if (kind == "macro") throw new DeckException("Una macro no puede contener otra");
                if (kind == "esperarobs")
                {
                    var end = DateTime.UtcNow.AddSeconds(45);
                    while (!Program.Obs.Connected) { if (DateTime.UtcNow > end) throw new DeckException("OBS no respondió en 45 segundos"); if (!Pause(200, stop)) return; }
                }
                else if (kind == "esperar")
                {
                    if (!int.TryParse(arg, out ms) || ms < 0 || (waited += ms) > MostWait) throw new DeckException("Las esperas de la macro suman más de un minuto");
                    if (!Pause(ms, stop)) return;
                }
                else if (kind == "audio") Sounds.Play(arg, true); // en una macro siempre empieza, nunca para
                else Program.Run(kind, arg);
            }
            catch (DeckException e) { throw new DeckException("Paso " + (i + 1) + " de " + steps.Count + " (" + NameOf(kind) + "): " + e.Message); }
        }
    }

    static string Key(object value) { return string.Join("\n", Steps(value).ToArray()); }

    // Desde el teléfono: contesta al acabar, o enseguida si va para largo.
    public static string Press(object value, string title)
    {
        string key = Key(value); Job j;
        if (title.Trim() == "") title = "Macro";
        lock (running)
        {
            if (running.TryGetValue(key, out j)) { j.Stop = true; return title + ": parada"; }
            running[key] = j = new Job();
        }
        new Thread(delegate()
        {
            string error = "";
            try { Run(value, delegate { return j.Stop; }); }
            catch (DeckException e) { error = e.Message; }
            catch (Exception e) { error = "No se pudo terminar: " + e.Message; }
            lock (running)
            {
                running.Remove(key); j.Error = error; j.Ended = true;
                if (j.Late && error != "") { failId++; failText = title + ". " + error; Program.Log("Macro: " + error); }
            }
            j.End.Set();
        }) { IsBackground = true }.Start();
        j.End.WaitOne(2500);
        lock (running)
        {
            if (!j.Ended) { j.Late = true; return title + ": en marcha. Toca otra vez para pararla"; }
            if (j.Error != "") throw new DeckException(j.Error);
            return "";
        }
    }

    public static bool On(object value)
    {
        lock (running) if (running.Count == 0) return false;
        try { string key = Key(value); lock (running) return running.ContainsKey(key); } catch (DeckException) { return false; }
    }

    // Un aviso que sale en los teléfonos aunque nadie haya tocado nada.
    public static void Tell(string text) { lock (running) { failId++; failText = text; } }

    // Último fallo de una macro larga, para que lo diga el teléfono.
    public static Dictionary<string, object> Fail() { lock (running) return new Dictionary<string, object> { { "id", failId }, { "texto", failText } }; }
}

// Momentos: apuntan el minuto de la grabación en un archivo de texto, uno por grabación, junto a los vídeos de OBS.
// El valor es "segundos:nombre"; los segundos se restan, porque el botón se toca después de que pase algo.
static class Moments
{
    static readonly object gate = new object();
    static string session = "", file = ""; static int count; static double last;

    static void Split(string v, out int back, out string label)
    {
        var m = System.Text.RegularExpressions.Regex.Match(v, "^(\\d{1,3}):(.*)$", System.Text.RegularExpressions.RegexOptions.Singleline);
        back = m.Success ? int.Parse(m.Groups[1].Value) : 0;
        label = (m.Success ? m.Groups[2].Value : v).Replace("\r", " ").Replace("\n", " ").Trim();
        if (label == "") label = "Momento";
    }

    public static void Check(string v)
    {
        int back; string label; Split(v, out back, out label);
        if (back > 120) throw new DeckException("un momento puede empezar 120 segundos antes como mucho");
        if (label.Length > 100) throw new DeckException("el nombre del momento puede tener 100 letras como mucho");
    }

    static string Clock(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(s))); return ((int)t.TotalHours).ToString("00") + t.ToString("\\:mm\\:ss"); }

    static string Folder(string dir)
    {
        try { if (dir != "" && Directory.Exists(dir)) return dir; } catch (Exception) { }
        return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
    }

    public static string Add(string v)
    {
        int back; string label; Split(v, out back, out label);
        lock (gate)
        {
            string dir; int run; double rec, live;
            Program.Obs.Times(out rec, out live, out run, out dir);
            if (rec < 0 && live < 0) throw new DeckException("No estás grabando ni en directo");
            double at = rec >= 0 ? rec : live;
            string now = (rec >= 0 ? "grabación " : "directo ") + run;
            if (now != session || at < last)
            {
                var began = DateTime.Now.AddSeconds(-at);
                file = Path.Combine(Folder(dir), "Momentos " + began.ToString("yyyy-MM-dd HH-mm-ss") + ".txt");
                session = now; count = 0;
            }
            last = at;
            string line = Clock(at - back) + "  " + label + (rec >= 0 && live >= 0 ? "  (en el directo, " + Clock(live - back) + ")" : "") + "\r\n";
            try
            {
                if (!File.Exists(file)) line = "Momentos " + (rec >= 0 ? "de la grabación" : "del directo") + " del " + DateTime.Now.AddSeconds(-at).ToString("dd/MM/yyyy, HH:mm") + "\r\n\r\n" + line;
                File.AppendAllText(file, line, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Program.Log("Momentos: " + e.Message); session = "";
                throw new DeckException("No se pudo guardar el momento en la carpeta de vídeos");
            }
            count++;
            Chapters.Add(label + (label == "Momento" ? " " + count : ""), live, rec, run, back, false);
            return label + (label == "Momento" ? " " + count : "") + ": " + Clock(at - back);
        }
    }

    // Abre en el PC la lista más reciente.
    public static string Show()
    {
        string dir = ""; int run; double rec, live;
        try { Program.Obs.Times(out rec, out live, out run, out dir); } catch (DeckException) { }
        var best = file != "" && File.Exists(file) ? new FileInfo(file) : null;
        try { foreach (var f in new DirectoryInfo(Folder(dir)).GetFiles("Momentos ????-??-?? ??-??-??.txt")) if (best == null || f.LastWriteTimeUtc > best.LastWriteTimeUtc) best = f; }
        catch (Exception) { }
        if (best == null) throw new DeckException("Todavía no has marcado ningún momento");
#if !PRUEBA
        Program.Open(best.FullName);
#endif
        return best.FullName;
    }
}

// Capítulos para YouTube: el minuto del directo y de la grabación en que empezó cada bloque de la escaleta y se marcó cada momento.
static class Chapters
{
    public class Mark { public double At; public string Name; public bool Block; }
    class Show { public string Kind; public DateTime Began; public int Run = -1; public double Last; public List<Mark> Marks = new List<Mark>(); }
    static readonly object gate = new object();
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "capitulos.json");
    static List<Show> all;

    static void Load()
    {
        if (all != null) return;
        all = new List<Show>();
        try
        {
            if (!File.Exists(FileName)) return;
            foreach (var o in Program.Items(Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)), "programas"))
            {
                var s = new Show { Kind = Json.Str(o, "tipo"), Began = new DateTime(long.Parse(Json.Str(o, "empezo")), DateTimeKind.Utc) };
                foreach (var m in Program.Items(o, "marcas")) { var one = new Mark { At = int.Parse(Json.Str(m, "s")), Name = Json.Str(m, "nombre"), Block = Json.Str(m, "bloque") == "True" }; s.Marks.Add(one); s.Last = Math.Max(s.Last, one.At); }
                all.Add(s);
            }
        }
        catch (Exception) { Program.Log("capitulos.json no se puede leer: los capítulos empiezan de cero."); }
    }
    static void Save()
    {
        var list = all.ConvertAll(s => (object)new Dictionary<string, object> { { "tipo", s.Kind }, { "empezo", s.Began.Ticks.ToString() }, { "marcas", s.Marks.ConvertAll(m => (object)new Dictionary<string, object> { { "s", (int)m.At }, { "nombre", m.Name }, { "bloque", m.Block } }) } });
        try
        {
            string tmp = FileName + ".tmp"; File.WriteAllText(tmp, Json.Write(new Dictionary<string, object> { { "programas", list } }), new UTF8Encoding(false));
            if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
        }
        catch (Exception e) { Program.Log("No se pudieron guardar los capítulos: " + e.Message); }
    }

    // "at" es lo que lleva y "back" cuánto antes empezó lo que se marca.
    static void Put(string kind, double at, double back, int run, string name, bool block)
    {
        if (at < 0) return;
        // Una grabación en pausa no avanza: además de la hora de inicio se mira si sigue siendo la misma.
        var began = DateTime.UtcNow.AddSeconds(-at);
        var s = all.FindLast(x => x.Kind == kind && (Math.Abs((x.Began - began).TotalSeconds) < 15 || run >= 0 && x.Run == run && at >= x.Last));
        if (s == null) { all.Add(s = new Show { Kind = kind, Began = began }); if (all.Count > 20) all.RemoveAt(0); }
        s.Run = run; s.Last = at;
        if (s.Marks.Count < 300) s.Marks.Add(new Mark { At = Math.Max(0, Math.Floor(at - back)), Name = name, Block = block });
    }
    public static void Add(string name, double live, double rec, int run, int back, bool block)
    {
        lock (gate) { Load(); Put("directo", live, back, -1, name, block); Put("grabacion", rec, back, run, name, block); if (live >= 0 || rec >= 0) Save(); }
    }
    public static void Block(string name)
    {
        if (!Program.Obs.Connected) return;
        try { double rec, live; int run; string dir; Program.Obs.Times(out rec, out live, out run, out dir); Add(name, live, rec, run, 0, true); }
        catch (DeckException) { }
    }

    // YouTube pide que el primero sea 0:00, que haya tres o más y que cada uno dure 10 segundos o más.
    public static string Text(List<Mark> marks, out int n)
    {
        var list = new List<Mark>(marks); var order = new Dictionary<Mark, int>(); for (int i = 0; i < list.Count; i++) order[list[i]] = i;
        list.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : order[a].CompareTo(order[b]));
        var res = new List<Mark>();
        foreach (var m in list)
        {
            if (res.Count == 0 && m.At >= 10) res.Add(new Mark { Name = "Inicio" });
            if (res.Count == 0) { res.Add(new Mark { At = 0, Name = m.Name, Block = m.Block }); continue; }
            var last = res[res.Count - 1];
            if (m.At - last.At >= 10) res.Add(new Mark { At = m.At, Name = m.Name, Block = m.Block });
            else if (m.Block || !last.Block) { last.Name = m.Name; last.Block = m.Block; }
        }
        var t = new StringBuilder();
        foreach (var m in res) { int s = (int)m.At; t.Append(s >= 3600 ? s / 3600 + ":" + (s / 60 % 60).ToString("00") : (s / 60).ToString()).Append(":" + (s % 60).ToString("00") + " " + m.Name.Replace("<", "").Replace(">", "").Trim() + "\n"); }
        n = res.Count;
        return t.ToString().TrimEnd('\n');
    }
    // Los momentos y bloques de un directo o de una grabación.
    public static List<Mark> Of(string kind, DateTime began, DateTime end)
    {
        lock (gate)
        {
            Load(); var s = all.FindLast(x => x.Kind == kind && (x.Began - began).TotalSeconds > -15 && x.Began <= end);
            var res = s == null ? new List<Mark>() : new List<Mark>(s.Marks); res.Sort((a, b) => a.At.CompareTo(b.At)); return res;
        }
    }
    // Para el editor, primero lo más reciente.
    public static List<object> List()
    {
        var res = new List<object>();
        lock (gate)
        {
            Load();
            for (int i = all.Count - 1; i >= 0; i--) { int n; string t = Text(all[i].Marks, out n); res.Add(new Dictionary<string, object> { { "titulo", (all[i].Kind == "directo" ? "Directo" : "Grabación") + " del " + all[i].Began.ToLocalTime().ToString("dd/MM/yyyy, HH:mm") }, { "texto", t }, { "n", n } }); }
        }
        return res;
    }
}

// Chat de Twitch, solo para leer. Entra sin cuenta, como permite Twitch, y solo mientras algún teléfono lo mira.
static class Chat
{
    const int Keep = 150;
    class Msg { public int N; public string Id, Login, Who, Color, Text, Kind; }
    class Room
    {
        public string Name, State = "Conectando con Twitch…"; public DateTime Asked; public bool Joined;
        public readonly List<Msg> List = new List<Msg>(); public int Next = 1;
        public long Stamp = (long)(DateTime.UtcNow - new DateTime(2020, 1, 1)).TotalMilliseconds; // cambia al borrar mensajes
    }
    static readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>();

    public static void Check(string v)
    {
        if (v == "") throw new DeckException("escribe el nombre del canal de Twitch");
        if (!System.Text.RegularExpressions.Regex.IsMatch(v, "^[a-z0-9_]{2,25}\\z")) throw new DeckException("ese nombre de canal de Twitch no es válido");
    }

    static bool Used(string name)
    {
        foreach (var b in Program.Buttons())
            foreach (var a in new[] { b, Program.Hold(b) }) if (Json.Str(a, "tipo") == "chat" && Json.Str(a, "valor") == name) return true;
        return false;
    }

    public static Dictionary<string, object> Read(string name, int from, long stamp)
    {
        if (!Used(name)) throw new DeckException("Ese chat ya no existe");
        lock (rooms)
        {
            Room r = Enter(name);
            bool all = stamp != r.Stamp || from >= r.Next;
            var res = new List<object>();
            foreach (var m in r.List)
                if (all || m.N > from) res.Add(new Dictionary<string, object> { { "n", m.N }, { "quien", m.Who }, { "color", m.Color }, { "texto", m.Text }, { "tipo", m.Kind } });
            return new Dictionary<string, object> { { "estado", r.State }, { "n", r.Next - 1 }, { "marca", r.Stamp }, { "todo", all }, { "mensajes", res }, { "pantalla", Graphic.Commenting(name) }, { "visto", Graphic.Seen } };
        }
    }

    static Room Enter(string name)
    {
        Room r;
        if (!rooms.TryGetValue(name, out r))
        {
            rooms[name] = r = new Room { Name = name, Asked = DateTime.UtcNow };
            var mine = r;
            new Thread(delegate() { Loop(mine); }) { IsBackground = true }.Start();
        }
        r.Asked = DateTime.UtcNow; return r;
    }
    // Para votaciones y sorteos.
    public static void Join(string name) { lock (rooms) Enter(name); }
    public static string Status(string name) { lock (rooms) { Room r; return rooms.TryGetValue(name, out r) ? r.State : ""; } }

    // Un mensaje a la pantalla del público, por su número.
    public static string Show(string name, int n)
    {
        if (!Used(name)) throw new DeckException("Ese chat ya no existe");
        lock (rooms)
        {
            Room r; Msg m = rooms.TryGetValue(name, out r) ? r.List.Find(x => x.N == n) : null;
            if (m == null) throw new DeckException("Ese mensaje ya no está en el chat");
            return Graphic.Comment(name, m.N, m.Id, m.Login, m.Who, m.Text, m.Color);
        }
    }

    // Con un comentario en pantalla se sigue escuchando, para quitarlo si lo borran en Twitch.
    static bool Idle(Room r) { lock (rooms) return (DateTime.UtcNow - r.Asked).TotalMinutes > 3 && Graphic.Commenting(r.Name) == 0 && !Poll.Wants(r.Name) && !Raffle.Wants(r.Name); }

    static void Loop(Room r)
    {
        int wait = 2;
        while (true)
        {
            r.Joined = false;
            try { Listen(r); } catch (Exception) { }
            if (r.Joined) wait = 2;
            lock (rooms)
            {
                if (Idle(r)) { rooms.Remove(r.Name); return; }
                r.State = "Sin conexión con Twitch. Reintentando…";
            }
            Thread.Sleep(wait * 1000);
            wait = Math.Min(30, wait * 2);
        }
    }

    static void Listen(Room r)
    {
        using (var c = new TcpClient())
        {
#if PRUEBA
            string host = "127.0.0.1"; int port; if (!int.TryParse(Json.Str(Program.Config, "chatPrueba"), out port)) port = 6667;
#else
            string host = "irc.chat.twitch.tv"; int port = 6697;
#endif
            if (!c.ConnectAsync(host, port).Wait(8000)) throw new IOException();
            Stream s = c.GetStream();
#if !PRUEBA
            var tls = new System.Net.Security.SslStream(s); s = tls;
            if (!tls.AuthenticateAsClientAsync(host, null, (System.Security.Authentication.SslProtocols)3072, true).Wait(8000)) throw new IOException(); // TLS 1.2
#endif
            using (s)
            using (var read = new StreamReader(s, new UTF8Encoding(false)))
            {
                Say(s, "CAP REQ :twitch.tv/tags twitch.tv/commands\r\nNICK justinfan" + new Random().Next(10000, 99999) + "\r\nJOIN #" + r.Name + "\r\n");
                DateTime began = DateTime.UtcNow, heard = began;
                while (true)
                {
                    var next = read.ReadLineAsync();
                    while (!next.Wait(500))
                    {
                        if (Idle(r)) return;
                        var now = DateTime.UtcNow;
                        if ((now - heard).TotalMinutes > 7) throw new IOException(); // Twitch pregunta cada cinco minutos
                        if (!r.Joined && (now - began).TotalSeconds > 10) lock (rooms) r.State = "Twitch no responde para «" + r.Name + "». Revisa el nombre del canal en el editor.";
                    }
                    if (next.Result == null) throw new IOException();
                    heard = DateTime.UtcNow;
                    if (next.Result.StartsWith("PING")) Say(s, "PONG" + next.Result.Substring(4) + "\r\n");
                    else if (!Take(r, next.Result)) throw new IOException();
                    if (Idle(r)) return;
                }
            }
        }
    }

    static void Say(Stream s, string t) { var b = Encoding.ASCII.GetBytes(t); s.Write(b, 0, b.Length); s.Flush(); }

    // Una línea: "@etiquetas :nombre!… ORDEN #canal :texto". Devuelve false si Twitch pide conectar de nuevo.
    static bool Take(Room r, string line)
    {
        var tags = new Dictionary<string, string>(); int k;
        if (line.StartsWith("@"))
        {
            if ((k = line.IndexOf(' ')) < 0) return true;
            foreach (string t in line.Substring(1, k - 1).Split(';')) { int e = t.IndexOf('='); if (e > 0) tags[t.Substring(0, e)] = t.Substring(e + 1); }
            line = line.Substring(k + 1);
        }
        string login = "", text = null;
        if (line.StartsWith(":"))
        {
            if ((k = line.IndexOf(' ')) < 0) return true;
            login = line.Substring(1, k - 1).Split('!')[0]; line = line.Substring(k + 1);
        }
        if ((k = line.IndexOf(" :")) >= 0) { text = line.Substring(k + 2); line = line.Substring(0, k); }
        string order = line.Split(' ')[0];
        if (order == "RECONNECT") return false;
        lock (rooms)
        {
            if (order == "ROOMSTATE") { r.Joined = true; r.State = ""; }
            else if (order == "PRIVMSG" && text != null)
            {
                string kind = "", badges = Tag(tags, "badges");
                if (text.StartsWith("\u0001ACTION ")) text = text.Substring(8);
                if (badges.Contains("broadcaster/")) kind = "canal"; else if (badges.Contains("moderator/")) kind = "mod";
                if (text.IndexOf("@" + r.Name, StringComparison.OrdinalIgnoreCase) >= 0) kind += " mio";
                string who = Tag(tags, "display-name");
                Poll.Hear(r.Name, login, text); Raffle.Hear(r.Name, login, Clean(who == "" ? login : who, 40), text);
                Put(r, new Msg { Id = Tag(tags, "id"), Login = login, Who = Clean(who == "" ? login : who, 40), Color = Bright(Tag(tags, "color"), login), Text = Clean(text, 500), Kind = kind.Trim() });
            }
            else if (order == "USERNOTICE")
            {
                string say = Clean(Tag(tags, "system-msg") + (text == null ? "" : ": " + text), 500);
                if (say != "") Put(r, new Msg { Id = Tag(tags, "id"), Login = Tag(tags, "login"), Who = "", Color = "", Text = say, Kind = "aviso" });
            }
            else if (order == "CLEARCHAT") { Graphic.Banned(r.Name, null, text); if (r.List.RemoveAll(m => text == null || m.Login == text) > 0) r.Stamp++; }
            else if (order == "CLEARMSG") { string id = Tag(tags, "target-msg-id"); if (id != "") Graphic.Banned(r.Name, id, null); if (id != "" && r.List.RemoveAll(m => m.Id == id) > 0) r.Stamp++; }
        }
        return true;
    }

    static void Put(Room r, Msg m) { m.N = r.Next++; r.List.Add(m); if (r.List.Count > Keep) r.List.RemoveAt(0); }

    static string Tag(Dictionary<string, string> tags, string k)
    {
        string v; if (!tags.TryGetValue(k, out v)) return "";
        var b = new StringBuilder();
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i] != '\\') { b.Append(v[i]); continue; }
            if (++i >= v.Length) break;
            b.Append(v[i] == 's' ? ' ' : v[i] == ':' ? ';' : v[i] == 'r' || v[i] == 'n' ? ' ' : v[i]);
        }
        return b.ToString();
    }

    static string Clean(string s, int most)
    {
        var b = new StringBuilder();
        foreach (char c in s) if (!char.IsControl(c)) b.Append(c);
        if (b.Length > most) b.Length = char.IsHighSurrogate(b[most - 1]) ? most - 1 : most;
        return b.ToString().Trim();
    }

    // Cada persona elige su color en Twitch. Los oscuros se aclaran para leerlos sobre negro.
    static string Bright(string hex, string login)
    {
        int n;
        if (hex.Length != 7 || !int.TryParse(hex.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out n))
        {
            n = 0; foreach (char c in login) n = (n * 31 + c) & 0xffffff;
            n = new[] { 0xff8a95, 0xff9f43, 0xf5b83d, 0x3ecf8e, 0x4da3ff, 0x8b93ff, 0xe59cff }[n % 7];
        }
        double[] p = { n >> 16 & 255, n >> 8 & 255, n & 255 };
        for (int i = 0; i < 20; i++)
        {
            double light = 0; double[] weight = { .2126, .7152, .0722 };
            for (int j = 0; j < 3; j++) { double x = p[j] / 255; light += weight[j] * (x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4)); }
            if ((light + .05) / .05 >= 6) break;
            for (int j = 0; j < 3; j++) p[j] += (255 - p[j]) * .12;
        }
        return "#" + ((int)p[0]).ToString("x2") + ((int)p[1]).ToString("x2") + ((int)p[2]).ToString("x2");
    }
}

// Contadores. El valor del botón es "clave:texto para OBS". Las cuentas están en contadores.json
// y cada una se escribe además en un archivo de texto, que OBS puede mostrar.
static class Counters
{
    static readonly string App = AppDomain.CurrentDomain.BaseDirectory, FileName = Path.Combine(App, "contadores.json");
    static readonly object gate = new object();
    static Dictionary<string, object> all;

    public static string Key(string v) { return v.Split(':')[0]; }
    static string Prefix(string v) { int k = v.IndexOf(':'); return k < 0 ? "" : v.Substring(k + 1); }
    static bool Good(string key) { return System.Text.RegularExpressions.Regex.IsMatch(key, "^[0-9a-z]{6,12}\\z"); }

    public static void Check(string v)
    {
        if (!Good(Key(v))) throw new DeckException("ese contador no es válido: vuelve a elegir la acción");
        if (Prefix(v).Length > 100) throw new DeckException("el texto para OBS puede tener 100 letras como mucho");
    }

    public static string FileOf(string key)
    {
        if (!Good(key)) throw new DeckException("Ese contador no es válido");
        return Path.Combine(App, "contadores", "contador-" + key + ".txt");
    }

    static Dictionary<string, object> All()
    {
        if (all != null) return all;
        try { if (File.Exists(FileName)) all = Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)); }
        catch (Exception) { Program.Log("contadores.json no se puede leer: las cuentas empiezan en cero."); }
        return all ?? (all = new Dictionary<string, object>());
    }

    public static int Get(string v)
    {
        int n;
        lock (gate) return int.TryParse(Json.Str(All(), Key(v)), out n) ? n : 0;
    }

    // Cada botón contador, también si está en la segunda función.
    static List<Dictionary<string, object>> Used()
    {
        var res = new List<Dictionary<string, object>>();
        foreach (var b in Program.Buttons())
            foreach (var a in new[] { b, Program.Hold(b) }) if (Json.Str(a, "tipo") == "contador" && Good(Key(Json.Str(a, "valor")))) res.Add(a);
        return res;
    }

    static void Show(string v)
    {
        try
        {
            string f = FileOf(Key(v)), t = Prefix(v) + Get(v);
            if (File.Exists(f) && File.ReadAllText(f, Encoding.UTF8) == t) return;
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, t, new UTF8Encoding(false));
        }
        catch (Exception e) { Program.Log("No se pudo escribir un contador: " + e.Message); }
    }

    // Deja los archivos al día al arrancar y al guardar en el editor.
    public static void Sync() { lock (gate) foreach (var a in Used()) Show(Json.Str(a, "valor")); }

    public static int Change(string key, string what)
    {
        lock (gate)
        {
            var a = Used().Find(x => Key(Json.Str(x, "valor")) == key);
            if (a == null) throw new DeckException("Ese contador ya no existe");
            string v = Json.Str(a, "valor");
            int n = Get(v);
            if (what == "ver") return n;
            n = what == "cero" ? 0 : what == "menos" ? Math.Max(-99999, n - 1) : what == "mas" ? Math.Min(999999, n + 1) : n;
            All()[key] = n;
            try { File.WriteAllText(FileName, Json.Write(All()), new UTF8Encoding(false)); }
            catch (Exception e) { Program.Log("No se pudo guardar contadores.json: " + e.Message); }
            Show(v);
            return n;
        }
    }

    public static int Add(string v) { return Change(Key(v), "mas"); }

    public static Dictionary<string, object> Open(string title, string v)
    {
        return new Dictionary<string, object> { { "contador", new Dictionary<string, object> { { "clave", Key(v) }, { "titulo", title }, { "n", Get(v) } } } };
    }
}

// Notas: cada una es el texto de un botón. Las líneas que empiezan por "- " son tareas; en notas.json solo se guarda cuáles están hechas.
static class Notes
{
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notas.json");
    static readonly object gate = new object();
    static HashSet<string> done;

    static HashSet<string> Done()
    {
        if (done != null) return done;
        done = new HashSet<string>();
        try
        {
            object v;
            if (File.Exists(FileName) && Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)).TryGetValue("hechas", out v))
                foreach (var o in (System.Collections.IEnumerable)v) if (o is string) done.Add((string)o);
        }
        catch (Exception) { Program.Log("notas.json no se puede leer: las tareas salen sin marcar."); }
        return done;
    }

    static string Title(Dictionary<string, object> b, bool held)
    {
        string t = held ? Json.Str(Program.Hold(b), "texto") : "";
        return t != "" ? t : Json.Str(b, "texto");
    }

    static Dictionary<string, object> Act(Dictionary<string, object> b, bool held)
    {
        var a = held ? Program.Hold(b) : b;
        return a != null && Json.Str(a, "tipo") == "nota" ? a : null;
    }

    public static bool Shows(Dictionary<string, object> b, string title) { foreach (bool h in new[] { false, true }) if (Act(b, h) != null && Title(b, h) == title) return true; return false; }

    public static Dictionary<string, object> Open(int n, bool held)
    {
        return new Dictionary<string, object> { { "nota", new Dictionary<string, object> { { "id", n }, { "largo", held }, { "titulo", Title(Program.Buttons()[n], held) } } } };
    }

    // Los números de los botones cambian al ordenarlos: si ya no es la misma, se busca por su título.
    static string Find(int n, bool held, string title)
    {
        var all = Program.Buttons();
        if (n >= 0 && n < all.Count && Act(all[n], held) != null && Title(all[n], held) == title) return Json.Str(Act(all[n], held), "valor");
        foreach (var b in all)
            foreach (bool h in new[] { false, true })
                if (Act(b, h) != null && Title(b, h) == title) return Json.Str(Act(b, h), "valor");
        throw new DeckException("Esa nota ya no existe");
    }

    static List<Dictionary<string, object>> Lines(string title, string text)
    {
        var res = new List<Dictionary<string, object>>();
        var seen = new Dictionary<string, int>();
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string t = raw.Trim();
            if (!t.StartsWith("- ")) { res.Add(new Dictionary<string, object> { { "t", raw } }); continue; }
            int k;
            seen.TryGetValue(t, out k);
            seen[t] = k + 1;
            string key = Program.Hash(title + "\n" + t + "\n" + k);
            res.Add(new Dictionary<string, object> { { "t", t.Substring(2).Trim() }, { "clave", key }, { "hecha", Done().Contains(key) } });
        }
        return res;
    }

    public static Dictionary<string, object> Get(Dictionary<string, object> q, bool mark)
    {
        int n;
        if (!int.TryParse(Json.Str(q, "id"), out n)) n = -1;
        string title = Json.Str(q, "titulo"), key = Json.Str(q, "clave");
        string text = Find(n, Json.Str(q, "largo") == "True", title);
        lock (gate)
        {
            if (mark)
            {
                bool any = false;
                foreach (var l in Lines(title, text))
                {
                    string k = Json.Str(l, "clave");
                    if (k == "" || (key != "todas" && k != key)) continue;
                    any = true;
                    if (key != "todas" && Json.Str(q, "hecha") == "True") Done().Add(k); else Done().Remove(k);
                }
                if (!any) throw new DeckException("Esa tarea ha cambiado en el PC");
                Save();
            }
            return new Dictionary<string, object> { { "titulo", title }, { "lineas", Lines(title, text) } };
        }
    }

    static void Save()
    {
        // Las tareas que ya no están en ninguna nota se olvidan.
        var now = new HashSet<string>();
        foreach (var b in Program.Buttons())
            foreach (bool h in new[] { false, true })
                if (Act(b, h) != null) foreach (var l in Lines(Title(b, h), Json.Str(Act(b, h), "valor"))) now.Add(Json.Str(l, "clave"));
        if (Profiles.List().Count < 2) done.IntersectWith(now);
        try { File.WriteAllText(FileName, Json.Write(new Dictionary<string, object> { { "hechas", new List<string>(done) } }), new UTF8Encoding(false)); }
        catch (Exception e) { Program.Log("No se pudo guardar notas.json: " + e.Message); }
    }
}

// Para qué se usa un teléfono. Cada función trae sus herramientas, sin tener que preparar páginas, y puede abrir directamente una pantalla.
class Role
{
    public string Id, Name, What, Opens, Also = ""; public string[] Tools; // "Texto|icono|tipo". Also: tipos que además coge de tus páginas.
    public static readonly Role[] All = {
        new Role { Id = "camara", Name = "Camarógrafo", What = "Abre su puesto de cámara: imagen final, luz de aire, avisos y voz con el equipo.", Opens = "puesto", Tools = new[] { "Mi cámara|foto|puesto", "Luz de cámara|vivo|luz", "Mensajes|chat|mensajes" }, Also = "listaequipo" },
        new Role { Id = "equipo", Name = "Sonido o producción", What = "Abre la voz con el equipo, los avisos y la imagen final. No lleva cámara.", Opens = "equipo", Tools = new[] { "Mi puesto|voz|puesto", "Mensajes|chat|mensajes" }, Also = "listaequipo" },
        new Role { Id = "direccion", Name = "Dirección", What = "Intercom, control de OBS y del ATEM, mensajes al presentador y comprobación.", Opens = "", Tools = new[] { "Intercom|voz|intercom", "OBS|vivo|panelobs", "ATEM|foto|panelatem", "Mensaje|chat|mensaje", "Comprobar|lista|revisar", "Mensajes|chat|mensajes" }, Also = "listaequipo planos repite votacion sorteo preguntas cinta patrocinadores ajustecamara croma fotosatem ptz grabaintercom retardo bajamusica" },
        new Role { Id = "presentador", Name = "Presentador", What = "Abre la pantalla con los mensajes, el tiempo y el guion.", Opens = "presentador", Tools = new[] { "Mi pantalla|escritorio|presentador" } } };
    public static Role Find(string id) { return Array.Find(All, r => r.Id == id); }
    public Dictionary<string, object> Page()
    {
        var all = new List<object>(Array.ConvertAll(Tools, t => { var p = t.Split('|'); return (object)new Dictionary<string, object> { { "texto", p[0] }, { "icono", p[1] }, { "color", "" }, { "tipo", p[2] }, { "valor", "" } }; }));
        var had = new HashSet<string>(); var also = new HashSet<string>(Also.Split(' '));
        foreach (var p in Program.Items(Program.Config, "paginas")) foreach (var b in Program.Items(p, "botones")) foreach (var x in new[] { b, Program.Hold(b) })
            if (x != null && also.Contains(Json.Str(x, "tipo")) && had.Add(Json.Str(x, "tipo") + "\n" + Json.Str(x, "valor"))) { var c = new Dictionary<string, object>(x); c.Remove("largo"); if (!c.ContainsKey("icono")) c["icono"] = "app"; all.Add(c); }
        return new Dictionary<string, object> { { "nombre", Name }, { "botones", all } };
    }
}

static class Phones
{
    // Only: páginas que puede usar; null son todas. Sound: volumen, música y YouTube.
    public class Phone { public string Role = ""; public string Id, Name, Seen; public bool Photos, Sound = true; public List<string> Only; public DateTime Last; }
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "telefonos.json");
    static readonly List<Phone> list = new List<Phone>();
    static readonly Dictionary<string, DateTime> denied = new Dictionary<string, DateTime>();
    static readonly List<KeyValuePair<string, TcpClient>> live = new List<KeyValuePair<string, TcpClient>>();
    static readonly object gate = new object();
    static string asking = "";
    static DateTime askedAt;

    public static void Load()
    {
        lock (gate)
        {
            list.Clear();
            if (!File.Exists(FileName)) return;
            try
            {
                object v;
                if (!Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)).TryGetValue("telefonos", out v)) return;
                foreach (var o in (System.Collections.IEnumerable)v)
                {
                    var d = o as Dictionary<string, object>;
                    if (Json.Str(d, "id").Length != 64) continue;
                    var p = new Phone { Id = Json.Str(d, "id"), Name = Json.Str(d, "nombre"), Seen = Json.Str(d, "visto"), Photos = Json.Str(d, "fotos") == "True", Sound = Json.Str(d, "sonido") != "False" };
                    object only; if (d.TryGetValue("paginas", out only)) p.Only = Names(only);
                    // Con función no hay páginas elegidas: la lista vacía hace que una versión anterior tampoco le abra nada.
                    if (Role.Find(Json.Str(d, "funcion")) != null) { p.Role = Json.Str(d, "funcion"); p.Only = new List<string>(); p.Sound = false; }
                    list.Add(p);
                }
            }
            catch (Exception) { Program.Log("telefonos.json no se puede leer: habrá que autorizar los teléfonos otra vez."); }
        }
    }

    static List<string> Names(object v)
    {
        var res = new List<string>();
        if (v is System.Collections.IEnumerable && !(v is string)) foreach (var s in (System.Collections.IEnumerable)v) if (s is string && !res.Contains((string)s)) res.Add((string)s);
        return res;
    }

    static void Save()
    {
        var o = list.ConvertAll(p =>
        {
            var d = new Dictionary<string, object> { { "id", p.Id }, { "nombre", p.Name }, { "visto", p.Seen }, { "fotos", p.Photos } };
            if (p.Only != null) { d["paginas"] = p.Only; d["sonido"] = p.Sound; }
            if (p.Role != "") d["funcion"] = p.Role;
            return (object)d;
        });
        try { File.WriteAllText(FileName, Json.Write(new Dictionary<string, object> { { "telefonos", o } }), new UTF8Encoding(false)); }
        catch (Exception e) { Program.Log("No se pudo guardar telefonos.json: " + e.Message); }
    }

    // Marca y modelo según el navegador, por ejemplo "HP Elite x3". Es orientativo: lo que cuenta es el número.
    public static string NameOf(string agent)
    {
        var m = System.Text.RegularExpressions.Regex.Match(agent, @"Windows Phone[^;)]*;(?: Android[^;)]*;)? ([^;)]+); ([^;)]+)");
        string s = m.Success ? m.Groups[1].Value + " " + m.Groups[2].Value : "";
        if (s == "" && (m = System.Text.RegularExpressions.Regex.Match(agent, @"Android [\d.]+; ([^;)]+)")).Success) s = m.Groups[1].Value.Split(new[] { " Build" }, StringSplitOptions.None)[0];
        if (s == "K") s = "Teléfono Android"; // Chrome oculta el modelo
        if (s == "") s = agent.Contains("iPhone") ? "iPhone" : agent.Contains("iPad") ? "iPad" : agent.Contains("Android") ? "Teléfono Android" : agent.Contains("Windows") ? "PC con Windows" : agent.Contains("Mac OS") ? "Mac o iPad" : "Dispositivo";
        s = System.Text.RegularExpressions.Regex.Replace(s, @"[^\w .()+-]", "").Trim();
        return s.Length > 32 ? s.Substring(0, 32) : s;
    }

    // Devuelve la huella del teléfono si está autorizado. Si no, lo pregunta en el PC.
    public static string Check(string token, string ip, string agent, string role)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(token, "^[0-9a-f]{32}\\z")) throw new DeckException("Recarga la página en el teléfono");
        string id;
        using (var h = SHA256.Create()) id = BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(token))).Replace("-", "").ToLowerInvariant();
        string code = (Convert.ToInt32(id.Substring(0, 6), 16) % 10000).ToString("D4"), today = DateTime.Now.ToString("yyyy-MM-dd");
        lock (gate)
        {
            var p = list.Find(x => x.Id == id);
            if (p != null)
            {
                p.Last = DateTime.UtcNow;
                if (p.Seen != today) { p.Seen = today; Save(); }
                return id;
            }
            DateTime until;
            if (denied.TryGetValue(ip, out until) && until > DateTime.UtcNow) throw new DeckException("El PC no ha autorizado este teléfono. Espera un minuto para volver a pedirlo.");
            // Se pregunta por uno cada vez. Si deja de insistir, su aviso caduca y le toca al siguiente.
            bool free = asking == "" || DateTime.UtcNow - askedAt > TimeSpan.FromSeconds(12);
            if (free) { asking = id; Window.Ask(id, NameOf(agent), ip, code, role); }
            if (asking == id) askedAt = DateTime.UtcNow;
        }
        throw new WaitException(code);
    }

    public static bool Waiting(string id) { lock (gate) return asking == id && DateTime.UtcNow - askedAt <= TimeSpan.FromSeconds(12); }

    public static void Answer(string id, string name, string ip, bool yes, string role)
    {
        lock (gate)
        {
            if (asking == id) asking = "";
            if (!yes) { denied[ip] = DateTime.UtcNow.AddMinutes(1); return; }
            if (list.Exists(x => x.Id == id)) return;
            var p = new Phone { Id = id, Name = name, Seen = DateTime.Now.ToString("yyyy-MM-dd") }; Give(p, role); list.Add(p);
            Save();
        }
    }

    public static bool Photos(string id) { lock (gate) return list.Exists(x => x.Id == id && x.Photos); }
    public static void AllowPhotos(string id) { lock (gate) { var p = list.Find(x => x.Id == id); if (p != null) { p.Photos = true; Save(); } } }
    public static string NameFor(string id) { lock (gate) { var p = list.Find(x => x.Id == id); return p == null ? "" : p.Name; } }

    public static bool Limited(string id, out List<string> pages, out bool sound) { lock (gate) { var p = list.Find(x => x.Id == id); pages = p == null ? null : p.Only; sound = p == null || p.Only == null || p.Sound; return pages != null; } }
    // Quien recibe los mensajes para dirección: esa función, o un teléfono sin límites.
    public static bool Leads(string id) { lock (gate) { var p = list.Find(x => x.Id == id); return p == null || p.Only == null || p.Role == "direccion"; } }
    public static Role RoleOf(string id) { lock (gate) { var p = list.Find(x => x.Id == id); return p == null ? null : Role.Find(p.Role); } }
    // "" es todo. Quien tenía páginas elegidas las pierde al darle una función.
    static void Give(Phone p, string role)
    {
        if (role != "" && Role.Find(role) == null) throw new DeckException("Esa función no existe");
        p.Role = role; p.Only = role == "" ? null : new List<string>(); p.Sound = role == "";
    }
    static bool Here(Phone p) { return DateTime.UtcNow - p.Last < TimeSpan.FromSeconds(12); }
    public static List<string> Live() { lock (gate) return list.FindAll(Here).ConvertAll(p => p.Name); }

    // Para el editor.
    public static Dictionary<string, object> State(List<object> pages)
    {
        lock (gate) return new Dictionary<string, object> { { "paginas", pages }, { "funciones", Array.ConvertAll(Role.All, r => (object)new Dictionary<string, object> { { "id", r.Id }, { "nombre", r.Name }, { "que", r.What } }) }, { "telefonos", list.ConvertAll(p => (object)new Dictionary<string, object> { { "id", p.Id }, { "nombre", p.Name }, { "visto", p.Seen }, { "ahora", Here(p) }, { "funcion", p.Role != "" ? p.Role : p.Only == null ? "" : "paginas" }, { "todo", p.Only == null }, { "paginas", p.Only ?? new List<string>() }, { "sonido", p.Sound } }) } };
    }
    public static void Change(Dictionary<string, object> q)
    {
        string id = Json.Str(q, "id"), name = Json.Str(q, "nombre").Trim(); object v = null; if (q != null) q.TryGetValue("paginas", out v);
        if (Json.Str(q, "quitar") == "True") { Forget(id); return; }
        if (q != null && q.ContainsKey("funcion"))
        {
            lock (gate)
            {
                var p = list.Find(x => x.Id == id); if (p == null) throw new DeckException("Ese teléfono ya no está autorizado");
                Give(p, Json.Str(q, "funcion")); Save(); Cut(id);
            }
            return;
        }
        if (q != null && q.ContainsKey("nombre") && !q.ContainsKey("todo") && name != "" && name.Length <= 32)
        {
            lock (gate) { var p = list.Find(x => x.Id == id); if (p == null) throw new DeckException("Ese teléfono ya no está autorizado"); p.Name = name; Save(); }
            return;
        }
        if (name == "" || name.Length > 32) throw new DeckException("El nombre puede tener de 1 a 32 letras");
        var pages = Json.Str(q, "todo") == "True" ? null : Names(v);
        if (pages != null && pages.Count == 0) throw new DeckException("Elige al menos una página");
        lock (gate)
        {
            var p = list.Find(x => x.Id == id); if (p == null) throw new DeckException("Ese teléfono ya no está autorizado");
            p.Name = name; p.Role = ""; p.Only = pages; p.Sound = pages == null || Json.Str(q, "sonido") == "True"; Save();
            Cut(id); // lo que tenga abierto vuelve a conectar, ya con los permisos nuevos
        }
    }
    // Al cambiar el nombre de una página, quien podía usarla la conserva.
    public static void Renamed(string from, string to)
    {
        lock (gate) { bool any = false; foreach (var p in list) { int i = p.Only == null ? -1 : p.Only.IndexOf(from); if (i >= 0) { p.Only[i] = to; any = true; } } if (any) Save(); }
    }
    static void Cut(string id) { foreach (var c in live) if (c.Key == id) try { c.Value.Close(); } catch (Exception) { } }

    public static List<Phone> All() { lock (gate) return new List<Phone>(list); }

    // Quita el acceso y corta lo que ese teléfono tenga abierto: pantalla, ratón o mando.
    public static void Forget(string id)
    {
        lock (gate)
        {
            list.RemoveAll(x => x.Id == id);
            Save();
            Cut(id);
        }
    }

    public static void Opened(string id, TcpClient c)
    {
        lock (gate)
        {
            if (!list.Exists(x => x.Id == id)) throw new DeckException("Este teléfono ya no está autorizado");
            live.Add(new KeyValuePair<string, TcpClient>(id, c));
        }
    }
    public static void Closed(TcpClient c) { lock (gate) live.RemoveAll(x => x.Value == c); }
}

// Aviso en la esquina que no toma el foco: lo que se teclea sigue yendo al programa que se estaba usando.
class CornerForm : WF.Form
{
    protected readonly WF.FlowLayoutPanel Box;
    protected CornerForm(string title)
    {
        Window.Style(this, title);
        MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = WF.FormStartPosition.Manual;
        Box = Window.Box(this);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    // Siempre visible. Con la propiedad TopMost, Windows sí le daría el foco.
    protected override WF.CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 8; return p; } }
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var a = WF.Screen.PrimaryScreen.WorkingArea;
        // Encima de otro aviso abierto, para no taparle los botones.
        int bottom = a.Bottom;
        foreach (WF.Form f in WF.Application.OpenForms) if (f is CornerForm && f != this && f.Visible) bottom = Math.Min(bottom, f.Top);
        if (bottom - Height - 16 < a.Top) bottom = a.Bottom;
        Location = new Dr.Point(a.Right - Width - 16, bottom - Height - 16);
    }
}

// Aviso mientras se graba una macro.
class RecordForm : CornerForm
{
    public RecordForm() : base("MiDeck: grabando")
    {
        var count = new WF.Label { AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 13f), Margin = new WF.Padding(0, 0, 0, 6), Text = "Grabando: 0 pasos" };
        Box.Controls.Add(count);
        Box.Controls.Add(Window.Text1("MiDeck está grabando lo que tecleas.\nNo escribas contraseñas. Para solo al minuto.", Window.Soft));
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 12, 0, 0) };
        row.Controls.Add(Window.Btn("Terminar", true, delegate { Recorder.Stop(false); }));
        row.Controls.Add(Window.Btn("Cancelar", false, delegate { Recorder.Stop(true); }));
        Box.Controls.Add(row);
        FormClosing += delegate(object o, WF.FormClosingEventArgs e) { if (e.CloseReason == WF.CloseReason.UserClosing) Recorder.Stop(true); };
        var t = new WF.Timer { Interval = 300, Enabled = true };
        t.Tick += delegate { int n = Recorder.Count(); count.Text = "Grabando: " + n + (n == 1 ? " paso" : " pasos"); Recorder.Tick(); };
        Disposed += delegate { t.Dispose(); };
    }
}

// Pregunta si se autoriza un teléfono. No toma el foco, para que una tecla pulsada en otro programa no conteste.
class AskForm : CornerForm
{
    readonly string id;
    string role = "";
    bool answered;
    public AskForm(string id, string name, string ip, string code, string want) : base("MiDeck: teléfono nuevo")
    {
        this.id = id; if (Role.Find(want) != null) role = want;
        var box = Box;
        box.Controls.Add(new WF.Label { Text = "¿Autorizar este teléfono?", AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 13f), Margin = new WF.Padding(0, 0, 0, 6) });
        box.Controls.Add(new WF.Label { Text = name + "  (" + ip + ")", UseMnemonic = false, AutoSize = true, Margin = new WF.Padding(0, 0, 0, 10) });
        box.Controls.Add(Window.Text1("Autorízalo solo si es tuyo y muestra este número:", Window.Soft));
        box.Controls.Add(new WF.Label { Text = code, AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 24f), Margin = new WF.Padding(0, 0, 0, 10) });
        box.Controls.Add(Window.Text1("¿Para qué lo vas a usar? Podrás cambiarlo después.", Window.Soft));
        var pick = new WF.FlowLayoutPanel { FlowDirection = WF.FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new WF.Padding(0, 4, 0, 12) };
        Action<string, string> add = (r, text) => { var o = new WF.RadioButton { Text = text, AutoSize = true, Checked = r == role, Margin = new WF.Padding(0, 2, 0, 2) }; o.CheckedChanged += delegate { if (o.Checked) role = r; }; pick.Controls.Add(o); };
        add("", "Todo MiDeck"); foreach (var r in Role.All) add(r.Id, r.Name);
        box.Controls.Add(pick);
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0) };
        row.Controls.Add(Window.Btn("Autorizar", true, delegate { End(name, ip, true); }));
        row.Controls.Add(Window.Btn("No autorizar", false, delegate { End(name, ip, false); }));
        box.Controls.Add(row);
        FormClosing += delegate(object o, WF.FormClosingEventArgs e) { if (!answered && e.CloseReason == WF.CloseReason.UserClosing) Phones.Answer(id, name, ip, false, ""); };
        var t = new WF.Timer { Interval = 1000, Enabled = true };
        t.Tick += delegate { if (!Phones.Waiting(id)) { answered = true; Close(); } };
        FormClosed += delegate { t.Dispose(); };
    }
    void End(string name, string ip, bool yes) { answered = true; Phones.Answer(id, name, ip, yes, role); Close(); }
}

// Conecta OBS sin pasar por el editor. Queda por encima de OBS para poder seguir los pasos.
class ObsForm : CornerForm
{
#if PRUEBA
    const string Exe = "obs64prueba";
#else
    const string Exe = "obs64";
#endif
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    static ObsForm open;
    public static bool Running { get { var l = Process.GetProcessesByName(Exe); foreach (var p in l) p.Dispose(); return l.Length > 0; } }
    DateTime until;
    string failed = "";

    public static void Go()
    {
        if (open == null) { open = new ObsForm(); open.FormClosed += delegate { open = null; }; open.Show(); }
        open.Activate();
    }

    ObsForm() : base("MiDeck: conectar OBS")
    {
        var state = new WF.Label { AutoSize = true, MaximumSize = new Dr.Size(Font.Height * 24, 0), Font = new Dr.Font("Segoe UI Semibold", 12f), Margin = new WF.Padding(0, 0, 0, 12) };
        Box.Controls.Add(state);
        Box.Controls.Add(Window.Text1("1. En OBS, abre Herramientas → Ajustes del servidor WebSocket.\n2. Marca «Habilitar servidor WebSocket» y pulsa Aplicar.\n3. Pulsa «Mostrar información de conexión» y copia la contraseña.\n4. Pégala aquí y pulsa Conectar:", Window.Soft));
        var key = new WF.TextBox { UseSystemPasswordChar = true, Width = Font.Height * 14, Margin = new WF.Padding(0, 4, 8, 0), AccessibleName = "Contraseña de OBS" };
        var line = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 10, 0, 14) };
        line.Controls.Add(key);
        line.Controls.Add(Window.Btn("Pegar", false, delegate
        {
            try { if (WF.Clipboard.ContainsText()) key.Text = WF.Clipboard.GetText().Trim(); } catch (ExternalException) { }
            key.Focus();
        }));
        Box.Controls.Add(line);
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0) };
        var go = Window.Btn("Conectar", true, delegate
        {
            string k = key.Text.Trim();
            if (k == "") { failed = "Pega primero la contraseña."; key.Focus(); return; }
            failed = "";
            try { Program.SaveObsKey(k); }
            catch (DeckException e) { failed = e.Message; return; }
            catch (Exception) { failed = "No se pudo guardar. Inténtalo otra vez."; return; }
            until = DateTime.UtcNow.AddSeconds(4);
            key.Text = "";
            Program.Obs.Retry();
        });
        row.Controls.Add(go);
        row.Controls.Add(Window.Btn("Ir a OBS", false, delegate
        {
            failed = "";
            bool any; IntPtr w = Find(out any);
            if (w == IntPtr.Zero) { failed = any ? "OBS está oculto. Ábrelo desde su icono junto al reloj." : "Abre OBS y vuelve a intentarlo."; return; }
            if (IsIconic(w)) ShowWindow(w, 9);
            SetForegroundWindow(w);
        }));
        row.Controls.Add(Window.Btn("Cerrar", false, delegate { Close(); }));
        Box.Controls.Add(row);
        AcceptButton = go;
        key.TextChanged += delegate { failed = ""; };
        var mine = new WF.CheckBox { Text = "Mostrar en el teléfono la página «Mi OBS»", AutoSize = true, Checked = ObsPage.Wanted, Margin = new WF.Padding(0, 14, 0, 0) };
        mine.CheckedChanged += delegate
        {
            if (mine.Checked == ObsPage.Wanted) return;
            try { Program.SaveObs("pagina", mine.Checked ? null : (object)false); failed = ""; }
            catch (Exception) { failed = "No se pudo guardar. Inténtalo otra vez."; mine.Checked = ObsPage.Wanted; }
        };
        Box.Controls.Add(mine);
        var careful = new WF.CheckBox { Text = "En «Mi OBS», preparar la escena con un toque y emitirla con otro", AutoSize = true, Checked = ObsPage.Careful, Margin = new WF.Padding(0, 6, 0, 0) };
        careful.CheckedChanged += delegate
        {
            if (careful.Checked == ObsPage.Careful) return;
            try { Program.SaveObs("preparar", careful.Checked ? (object)true : null); failed = ""; }
            catch (Exception) { failed = "No se pudo guardar. Inténtalo otra vez."; careful.Checked = ObsPage.Careful; }
        };
        Box.Controls.Add(careful);

        Action draw = delegate
        {
            bool any, here = Program.Obs.Here, ok = Program.Obs.Connected; Find(out any);
            string t = failed != "" ? failed
                : ok ? ObsPage.Text()
                : Program.Obs.Refused ? (Program.Obs.HasKey ? "La contraseña no es correcta." : "OBS está listo. Falta la contraseña.")
                : DateTime.UtcNow < until ? "Conectando…"
                : here && !any ? "OBS no está abierto."
                : here ? "OBS está abierto, pero falta activar su servidor WebSocket."
                : "OBS no responde en " + Json.Str(Json.Obj(Program.Config, "obs"), "direccion") + ".";
            if (state.Text != t) state.Text = t;
            state.ForeColor = ok && failed == "" ? Dr.Color.FromArgb(62, 207, 142) : Dr.Color.FromArgb(255, 196, 87);
        };
        draw();
        var timer = new WF.Timer { Interval = 300, Enabled = true };
        timer.Tick += delegate { draw(); };
        Disposed += delegate { timer.Dispose(); };
        Shown += delegate { key.Focus(); };
    }

    static IntPtr Find(out bool any)
    {
        var w = IntPtr.Zero; any = false;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(Exe))
            using (p) { any = true; try { if (w == IntPtr.Zero) w = p.MainWindowHandle; } catch (InvalidOperationException) { } }
        return w;
    }
}

// Mezclador de vídeo ATEM de Blackmagic, por la red (UDP 9910), igual que ATEM Software Control.
// Los dos pueden estar conectados a la vez. Solo se maneja el primer M/E.
static partial class Atem
{
    const int Port = 9910;
    class Packet { public int Id, Tries; public byte[] Data; public DateTime Sent; public readonly ManualResetEvent Done = new ManualResetEvent(false); }
    class Source { public int Id, Kind; public string Name; }

    static readonly object gate = new object();
    static readonly AutoResetEvent wake = new AutoResetEvent(false);
    static Socket sock;
    static readonly byte[] session = new byte[2];
    static readonly List<Packet> flight = new List<Packet>();
    static readonly SortedDictionary<int, Source> sources = new SortedDictionary<int, Source>();
    static readonly SortedDictionary<int, bool> dsk = new SortedDictionary<int, bool>(), key = new SortedDictionary<int, bool>();
    static readonly SortedDictionary<int, Source> toAux = new SortedDictionary<int, Source>();
    static readonly SortedDictionary<int, string> macros = new SortedDictionary<int, string>();
    static readonly SortedDictionary<int, int> aux = new SortedDictionary<int, int>();
    static readonly HashSet<int> dskMoving = new HashSet<int>();
    static readonly int[] rates = new int[3]; // cuadros de Mezcla, Dip y Cortinilla
    static int lastIn, lastOut, program, preview, style, bar, macro = -1, firmware; static double fps = 25;
    static readonly HashSet<int> onAir = new HashSet<int>(), onNext = new HashSet<int>(); // según el propio ATEM: cuenta también rótulos y transiciones
    static long lostUntil;
    static bool ready, full, black, fading, moving, waiting;
    static volatile bool again;
    static string product = "";

    public static string Address { get { return Json.Str(Json.Obj(Program.Config, "atem"), "direccion"); } }
    public static bool Connected { get { lock (gate) return ready; } }
    public static int Live { get { lock (gate) return program; } }
    static int cuts; public static int Cuts { get { lock (gate) return cuts; } } // cuántas veces ha cambiado el programa

    // Solo direcciones de la red local, escritas con números.
    public static string Clean(string s)
    {
        IPAddress a; s = (s ?? "").Trim();
        if (s == "") return "";
        if (!System.Text.RegularExpressions.Regex.IsMatch(s, "^\\d{1,3}(\\.\\d{1,3}){3}\\z") || !IPAddress.TryParse(s, out a)) throw new DeckException("Escribe la dirección con números, como 192.168.1.240");
        var b = a.GetAddressBytes();
        bool ok = b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 169 && b[1] == 254);
#if PRUEBA
        ok |= b[0] == 127;
#endif
        if (!ok) throw new DeckException("Esa dirección no es de tu red local");
        return a.ToString();
    }

    // Si no responde en su dirección, se usa la del único ATEM que aparezca en la red, sin cambiar la guardada.
    static volatile string instead, why = "";
    static volatile bool scan, searching;

    public static void Retry() { instead = null; why = ""; again = true; wake.Set(); }
    // Se ha enchufado un cable, ha cambiado la red o lo piden desde el teléfono: no hay que esperar al próximo intento.
    public static void Hurry() { if (Connected || Address == "") return; scan = true; wake.Set(); }
    public static bool Busy { get { return searching || scan; } }
    public static string Place { get { return instead ?? Address; } }

    // Por qué no responde, según los cables y las redes de este PC.
    static string Why(string a)
    {
        string start = a.Substring(0, a.LastIndexOf('.') + 1); bool same = start.StartsWith("127."), dead = false;
        foreach (var i in NetworkInterface.GetAllNetworkInterfaces())
            foreach (var u in i.GetIPProperties().UnicastAddresses)
            {
                if (u.Address.AddressFamily != AddressFamily.InterNetwork || !u.Address.ToString().StartsWith(start)) continue;
                if (i.OperationalStatus == OperationalStatus.Up) same = true; else if (i.NetworkInterfaceType != NetworkInterfaceType.Wireless80211) dead = true;
            }
        if (same) return "El ATEM no responde en " + a + ". Mira que esté encendido y conectado a la red. Si lo está, comprueba su dirección con ATEM Setup";
        if (dead) return "Al PC no le llega señal por el cable de red del ATEM. Enciende el ATEM y mira que el cable esté bien metido en los dos extremos";
        return "El ATEM usa la dirección " + a + ", que es de otra red. Conéctalo por USB y ponle una de la red de este PC con ATEM Setup";
    }

    static void Clear()
    {
        lock (gate)
        {
            if (sock != null) { sock.Close(); sock = null; }
            foreach (var p in flight) p.Tries = -1;
            foreach (var p in flight) p.Done.Set();
            flight.Clear(); sources.Clear(); dsk.Clear(); key.Clear(); toAux.Clear(); macros.Clear(); aux.Clear(); dskMoving.Clear(); onAir.Clear(); onNext.Clear();
            ClearMore(); Array.Clear(rates, 0, 3); bar = firmware = 0; macro = -1; fps = 25; waiting = false;
            ready = black = fading = moving = false; product = ""; lastIn = lastOut = 0;
        }
    }

    public static void Loop()
    {
        int fails = 0; string told = "";
        NetworkChange.NetworkAddressChanged += delegate { Hurry(); };
        while (true)
        {
            string a = "";
            try
            {
                a = Clean(Place);
                if (a != "") { again = false; Talk(a, delegate { fails = 0; why = ""; scan = false; Program.Log("ATEM conectado: " + product + (instead == null ? "" : ", en " + instead)); told = ""; }); }
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            catch (DeckException e) { if (e.Message != told) Program.Log("ATEM: " + e.Message); told = e.Message; }
            catch (Exception e) { Program.Log("ATEM: " + e.Message); }
            if (Connected && !again) { Interlocked.Exchange(ref lostUntil, DateTime.UtcNow.AddSeconds(20).Ticks); Program.Log("ATEM: se perdió la conexión"); }
            Clear();
            if (a != "" && !again)
            {
                fails++; instead = null;
                try { if (Look(a, fails)) continue; }
                catch (Exception e) { Program.Log("ATEM, al buscarlo: " + e.Message); }
                finally { searching = false; }
            }
            wake.WaitOne(a == "" ? 3000 : again || scan ? 50 : Math.Min(5000, 1000 * fails));
        }
    }

    // Explica el fallo y, de vez en cuando, busca el ATEM en otra dirección. Devuelve true si hay que probar ya.
    static bool Look(string a, int fails)
    {
        try { a = Clean(Address); } catch (DeckException) { return false; }
        if (a == "") return false;
        string now = Why(a);
        if (now != why) { why = now; Program.Log("ATEM: " + now); }
        if (!scan && fails != 2 && fails % 60 != 0) return false;
        searching = true; scan = false;
        var found = Search();
        if (found.Contains(a)) return true;
        if (found.Count == 1) { instead = found[0]; return true; }
        if (found.Count > 1) why = "Hay varios ATEM en la red. En el PC, abre «Conectar ATEM» y elige uno";
        return false;
    }

    static void Talk(string address, Action joined)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        lock (gate) sock = s;
        s.ReceiveBufferSize = 1 << 20;
        s.Connect(new IPEndPoint(IPAddress.Parse(address), Port)); // descarta lo que llegue de otra dirección
        s.Send(Hello);
        var buf = new byte[2048]; var heard = DateTime.UtcNow; bool open = false, was = false; var look = DateTime.MinValue;
        while (!again)
        {
            if (s.Poll(20000, SelectMode.SelectRead))
            {
                int n = s.Receive(buf);
                if (n >= 12 && (((buf[0] & 7) << 8) | buf[1]) == n) { heard = DateTime.UtcNow; lock (gate) Take(buf, n, ref open); }
            }
            if (was && DateTime.UtcNow > look)
            {
                look = DateTime.UtcNow.AddSeconds(1); var cams = new List<object>(); int keys;
                lock (gate)
                {
                    foreach (var x in sources.Values) if (x.Kind == 0 && cams.Count < 16) cams.Add(new Dictionary<string, object> { { "id", x.Id }, { "nombre", x.Name } });
                    keys = Math.Min(4, dsk.Count);
                }
                AtemPage.Take(cams, keys);
            }
            if ((DateTime.UtcNow - heard).TotalSeconds > (open ? 5 : 2)) throw new DeckException("no responde en " + address);
            lock (gate)
            {
                Resend(-1);
                if (ready && !was) { was = true; full = false; } else if (was || !ready) continue;
            }
            joined();
        }
    }

    // Sonido. Los ATEM con mezclador clásico y los que llevan Fairlight usan órdenes distintas; una entrada de Fairlight puede tener dos partes.
    class Strip { public byte[] Key; public int Mode, Can; public double Db; }
    static readonly SortedDictionary<int, SortedDictionary<string, Strip>> sound = new SortedDictionary<int, SortedDictionary<string, Strip>>();
    static readonly Dictionary<int, int> soundWas = new Dictionary<int, int>();
    static bool fair; static double general = double.NaN;
    static int dves; static readonly SortedDictionary<int, int> keyKind = new SortedDictionary<int, int>(), keyFill = new SortedDictionary<int, int>();
    static readonly Dictionary<int, int[]> keyAt = new Dictionary<int, int[]>(); // tamaño y posición, en milésimas

    static int I32(byte[] b, int i) { return b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]; }
    static byte[] B32(int v) { return new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }
    // El deslizador va de 0 a 100: 80 es 0 dB, 100 casi +6 y 0, sin sonido.
    static double ToDb(int level) { return level <= 0 ? -100 : 60 * Math.Log10(level / 80.0); }
    static int ToLevel(double db) { return db <= -90 ? 0 : Math.Max(1, Math.Min(100, (int)Math.Round(80 * Math.Pow(10, db / 60)))); }
    static double Classic(int v) { return v <= 0 ? -100 : 20 * Math.Log10(v / 32768.0); }

    static bool ReadMore(string name, byte[] b, int d, int n)
    {
        if (name == "_top") { int at = 8 + (firmware > 0x2001d ? 1 : 0); dves = n > at ? b[d + at] : 0; }
        else if (name == "AMIP" && n >= 14) Part(U16(b, d), "", null, b[d + 8], 7, Classic(U16(b, d + 10)));
        else if (name == "AMMO" && n >= 2) general = Classic(U16(b, d));
        else if (name == "FASP" && n >= 50) { fair = true; var k = new byte[8]; Array.Copy(b, d + 8, k, 0, 8); Part(U16(b, d), BitConverter.ToString(k), k, b[d + 49] >> 1, b[d + 48], I32(b, d + 44) / 100.0); }
        else if (name == "FASD" && n >= 16) { SortedDictionary<string, Strip> parts; int id = U16(b, d); if (sound.TryGetValue(id, out parts)) { parts.Remove(BitConverter.ToString(b, d + 8, 8)); if (parts.Count == 0) sound.Remove(id); } }
        else if (name == "FAMP" && n >= 16) { fair = true; general = I32(b, d + 12) / 100.0; }
        else if (name == "KeBP" && n >= 10 && b[d] == 0) { keyKind[b[d + 1] + 1] = b[d + 2]; keyFill[b[d + 1] + 1] = U16(b, d + 6); }
        else if (name == "KeDV" && n >= 20 && b[d] == 0) keyAt[b[d + 1] + 1] = new[] { I32(b, d + 4), I32(b, d + 8), I32(b, d + 12), I32(b, d + 16) };
        else return ReadTools(name, b, d, n);
        return true;
    }
    static void Part(int id, string key, byte[] raw, int mode, int can, double db)
    {
        SortedDictionary<string, Strip> parts;
        if (!sound.TryGetValue(id, out parts)) sound[id] = parts = new SortedDictionary<string, Strip>(StringComparer.Ordinal);
        parts[key] = new Strip { Key = raw, Mode = mode, Can = can, Db = db };
    }
    static void ClearMore() { ClearTools(); sound.Clear(); soundWas.Clear(); fair = false; general = double.NaN; dves = 0; keyKind.Clear(); keyFill.Clear(); keyAt.Clear(); }

    static string SoundName(int id)
    {
        Source s; if (sources.TryGetValue(id, out s)) return s.Name;
        if (id == 1001) return "Entrada XLR";
        if (id == 1101) return "Entrada AES";
        if (id == 1201) return "Entrada RCA";
        if (id > 1300 && id < 1400) return "Micrófono " + (id - 1300);
        if (id > 2000 && id < 2100) return "Reproductor " + (id - 2000);
        return "Sonido " + id;
    }
    // 0 cerrado, 1 abierto y 2 abierto solo cuando su cámara está al aire.
    static int Mode(int id) { SortedDictionary<string, Strip> parts; int m = 0; if (sound.TryGetValue(id, out parts)) foreach (var p in parts.Values) m = Math.Max(m, p.Mode); return m; }

    static void Sound(string[] p)
    {
        int id = int.Parse(p[1]), mode = 0, level = 0; var parts = new List<Strip>(); bool f, set = p[0] == "sonido";
        lock (gate)
        {
            if (!ready) throw new DeckException(State());
            f = fair;
            if (id == 0) { if (set || double.IsNaN(general)) throw new DeckException("Este ATEM no deja cambiar ese sonido"); }
            else { SortedDictionary<string, Strip> all; if (!sound.TryGetValue(id, out all)) throw new DeckException("Este ATEM no tiene ese sonido"); parts.AddRange(all.Values); }
            if (set)
            {
                int now = Mode(id), was;
                if (p.Length > 2) mode = p[2] == "si" ? 1 : p[2] == "no" ? 0 : 2; else mode = now != 0 ? 0 : soundWas.TryGetValue(id, out was) ? was : 1;
                if (now != 0) soundWas[id] = now;
                if (parts.Exists(x => (x.Can & 1 << mode) == 0)) throw new DeckException("Ese sonido del ATEM no admite esa opción");
            }
            else level = Math.Min(100, int.Parse(p[2]));
        }
        double db = ToDb(level); var cents = B32(level == 0 ? -10000 : (int)Math.Round(db * 100)); int old = level == 0 ? 0 : (int)(Math.Pow(10, db / 20) * 32768);
        if (id == 0)
        {
            if (f) { var m = new byte[20]; m[0] = 8; cents.CopyTo(m, 12); Send("CFMP", m); }
            else Send("CAMM", 1, 0, (byte)(old >> 8), (byte)old, 0, 0, 0, 0);
            return;
        }
        foreach (var one in parts)
        {
            if (f)
            {
                var m = new byte[48]; if (set) m[0] = 1; else m[1] = 0x80;
                m[2] = (byte)(id >> 8); m[3] = (byte)id; one.Key.CopyTo(m, 8); cents.CopyTo(m, 40); m[44] = (byte)(1 << mode); Send("CFSP", m);
            }
            else Send("CAMI", (byte)(set ? 1 : 2), 0, (byte)(id >> 8), (byte)id, (byte)mode, 0, (byte)(old >> 8), (byte)old, 0, 0, 0, 0);
        }
    }

    // Imagen dentro de imagen: una cámara pequeña sobre el programa. Usa un Key con efectos (DVE), que no todos los modelos tienen.
    static int PipKey()
    {
        if (dves == 0 || key.Count == 0) return 0;
        foreach (var k in keyKind) if (k.Value == 3 && key.ContainsKey(k.Key)) return k.Key;
        int last = 0; foreach (int k in key.Keys) last = k; return last;
    }
    static int[] Spot(string at, string size)
    {
        int s = size == "p" ? 250 : size == "m" ? 350 : 500, x = 16 * (1000 - s) - 600, y = 9 * (1000 - s) - 600;
        return at == "centro" ? new[] { s, s, 0, 0 } : new[] { s, s, at.EndsWith("izq") ? -x : x, at[0] == 'a' ? y : -y };
    }
    static readonly string[] Spots = { "aizq", "ader", "bizq", "bder", "centro" };
    // "sitio:tamaño:fuente" de lo que se ve ahora, o vacío. Si se ha colocado a mano desde otro programa, el sitio va vacío.
    static string PipNow()
    {
        int k = PipKey(), kind, fill; bool on; int[] at;
        if (k == 0 || !key.TryGetValue(k, out on) || !on || !keyKind.TryGetValue(k, out kind) || kind != 3) return "";
        keyFill.TryGetValue(k, out fill);
        if (keyAt.TryGetValue(k, out at)) foreach (string z in new[] { "p", "m", "g" }) foreach (string s in Spots)
        {
            var want = Spot(s, z); bool same = true; for (int i = 0; i < 4; i++) same &= Math.Abs(want[i] - at[i]) < 20;
            if (same) return s + ":" + z + ":" + fill;
        }
        return "::" + fill;
    }
    static void Pip(string[] p)
    {
        int k, n = 0, kind; bool on, off = p[1] == "no"; string now;
        lock (gate)
        {
            if (!ready) throw new DeckException(State());
            k = PipKey(); if (k == 0) throw new DeckException("Este modelo de ATEM no puede poner una imagen dentro de otra");
            now = PipNow(); key.TryGetValue(k, out on);
            if (!keyKind.TryGetValue(k, out kind)) kind = -1;
            if (off && now == "") return;
            if (!off)
            {
                n = int.Parse(p[3]); if (!sources.ContainsKey(n)) throw new DeckException("Este ATEM no tiene la entrada " + n);
                if (now == p[1] + ":" + p[2] + ":" + n) { if (p.Length > 4) return; off = true; }
                else if (on && kind != 3) throw new DeckException("El Key " + k + " del ATEM ya está al aire con otra cosa. Quítalo antes");
            }
        }
        byte i = (byte)(k - 1);
        if (off) { Send("CKOn", 0, i, 0, 0); return; }
        Send("CKeF", 0, i, (byte)(n >> 8), (byte)n);
        if (kind != 3) Send("CKTp", 1, 0, i, 3, 0, 0, 0, 0);
        var at = Spot(p[1], p[2]); var m = new byte[64]; m[3] = 0x1f; m[5] = i;
        for (int j = 0; j < 4; j++) B32(at[j]).CopyTo(m, 8 + 4 * j);
        Send("CKDV", m);
        if (!on) Send("CKOn", 0, i, 1, 0);
    }

    static void PanelMore(Dictionary<string, object> d)
    {
        var list = new List<object>();
        foreach (var s in sound)
        {
            Strip one = null; int can = 7; foreach (var x in s.Value.Values) { if (one == null) one = x; can &= x.Can; }
            list.Add(new Dictionary<string, object> { { "id", s.Key }, { "nombre", SoundName(s.Key) }, { "modo", Mode(s.Key) }, { "nivel", ToLevel(one.Db) }, { "puede", can } });
        }
        d["sonido"] = list; d["general"] = double.IsNaN(general) ? null : (object)ToLevel(general);
        var now = PipNow().Split(':');
        d["pip"] = PipKey() == 0 ? null : new Dictionary<string, object> { { "on", now.Length == 3 }, { "sitio", now[0] }, { "tam", now.Length == 3 ? now[1] : "" }, { "fuente", now.Length == 3 ? int.Parse(now[2]) : -1 } };
    }

    static readonly byte[] Hello = { 0x10, 0x14, 0x53, 0xab, 0, 0, 0, 0, 0, 0x3a, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 };
    static int U16(byte[] b, int i) { return b[i] << 8 | b[i + 1]; }

    static void Ack(int id) { sock.Send(new byte[] { 0x80, 12, session[0], session[1], (byte)(id >> 8), (byte)id, 0, 0, 0, 0, 0, 0 }); }

    static void Take(byte[] b, int n, ref bool open)
    {
        int flags = b[0] >> 3, id = U16(b, 10);
        session[0] = b[2]; session[1] = b[3];
        if ((flags & 2) != 0)
        {
            if (n > 12 && b[12] != 2) { full = b[12] == 3; throw new DeckException("rechaza la conexión"); }
            open = true; lastIn = id; Ack(id);
            return;
        }
        if (!open) return;
        if ((flags & 8) != 0) Resend(U16(b, 6)); // pide que se repita desde ese paquete
        if ((flags & 16) != 0)
        {
            int done = U16(b, 4);
            for (int i = flight.Count - 1; i >= 0; i--) if (((done - flight[i].Id) & 0x7fff) < 0x4000) { flight[i].Done.Set(); flight.RemoveAt(i); }
        }
        if ((flags & 1) != 0)
        {
            int ahead = (id - lastIn) & 0x7fff;
            // Uno adelantado se descarta sin confirmar: el ATEM repite desde el que falta.
            if (ahead == 1) { lastIn = id; Ack(id); Read(b, 12, n); }
            else if (ahead == 0 || ahead > 0x4000) Ack(lastIn);
        }
    }

    // from -1: solo los que llevan demasiado sin confirmar.
    static void Resend(int from)
    {
        var now = DateTime.UtcNow;
        foreach (var p in flight)
        {
            if (from >= 0 ? ((p.Id - from) & 0x7fff) >= 0x4000 : (now - p.Sent).TotalMilliseconds < 80) continue;
            if (++p.Tries > 12) throw new DeckException("dejó de confirmar las órdenes");
            p.Sent = now; p.Data[0] |= 0x20; sock.Send(p.Data);
        }
    }

    static string Text(byte[] b, int at, int max)
    {
        int n = 0; while (n < max && b[at + n] != 0) n++;
        return Encoding.UTF8.GetString(b, at, n).Trim();
    }

    static void Read(byte[] b, int at, int end)
    {
        while (at + 8 <= end)
        {
            int len = U16(b, at); if (len < 8 || at + len > end) return;
            string name = Encoding.ASCII.GetString(b, at + 4, 4); int d = at + 8, n = len - 8;
            at += len;
            if (name == "_pin" && n > 0) product = Text(b, d, Math.Min(n, 40));
            else if (name == "InCm") ready = true;
            else if (name == "InPr" && n >= 36)
            {
                var x = new Source { Id = U16(b, d), Name = Text(b, d + 2, 20), Kind = b[d + 32] };
                if (x.Name == "") x.Name = x.Id == 0 ? "Negro" : "Entrada " + x.Id;
                // Solo lo que se puede poner en programa: ni salidas ni máscaras.
                if ((b[d + 35] & 1) != 0 && (x.Kind <= 4 || x.Kind == 6)) sources[x.Id] = x; else sources.Remove(x.Id);
                if ((b[d + 34] & 1) != 0) toAux[x.Id] = x; else toAux.Remove(x.Id);
            }
            else if (name == "_ver" && n >= 4) firmware = U16(b, d) << 16 | U16(b, d + 2);
            else if (name == "VidM" && n >= 1) fps = b[d] < Rates.Length ? Rates[b[d]] : 25;
            else if (name == "MPrp" && n >= 8)
            {
                int m = U16(b, d), size = Math.Min(U16(b, d + 4), n - 8);
                string title = Text(b, d + 8, size);
                if (b[d + 2] != 0) macros[m] = title == "" ? "Macro " + (m + 1) : title; else macros.Remove(m);
            }
            else if (name == "MRPr" && n >= 4) { macro = (b[d] & 3) != 0 ? U16(b, d + 2) : -1; waiting = (b[d] & 2) != 0; }
            else if (name == "TlSr" && n >= 2)
            {
                onAir.Clear(); onNext.Clear();
                for (int i = 0, k = d + 2; i < U16(b, d) && k + 3 <= d + n; i++, k += 3)
                {
                    if ((b[k + 2] & 1) != 0) onAir.Add(U16(b, k));
                    if ((b[k + 2] & 2) != 0) onNext.Add(U16(b, k));
                }
            }
            else if (name == "AuxS" && n >= 4) aux[b[d] + 1] = U16(b, d + 2);
            else if (ReadMore(name, b, d, n)) continue;
            else if (n < 4 || (name == "DskS" ? false : b[d] != 0)) continue; // otros M/E
            else if (name == "PrgI")
            {
                int now = U16(b, d + 2); bool news = ready && now != program; program = now; if (news) cuts++;
                if (news) ThreadPool.QueueUserWorkItem(delegate { Auto.Happened("camaraatem", now.ToString()); });
            }
            else if (name == "PrvI") preview = U16(b, d + 2);
            else if (name == "TrPs") { moving = b[d + 1] == 1; if (n >= 6) bar = U16(b, d + 4); }
            else if (name == "TMxP") rates[0] = b[d + 1];
            else if (name == "TDpP") rates[1] = b[d + 1];
            else if (name == "TWpP") rates[2] = b[d + 1];
            else if (name == "TrSS") style = b[d + 3];
            else if (name == "FtbS") { black = b[d + 1] == 1; fading = b[d + 2] == 1; }
            else if (name == "KeOn") key[b[d + 1] + 1] = b[d + 2] == 1;
            else if (name == "DskS") { dsk[b[d] + 1] = b[d + 1] == 1; if (b[d + 2] == 1) dskMoving.Add(b[d] + 1); else dskMoving.Remove(b[d] + 1); }
        }
    }

    // Espera la confirmación: así el teléfono sabe si la orden llegó.
    static void Send(string name, params byte[] data)
    {
        Packet p;
        lock (gate)
        {
            if (!ready) throw new DeckException(State());
            lastOut = (lastOut + 1) & 0x7fff;
            int len = 20 + data.Length;
            var b = new byte[len];
            b[0] = (byte)(8 | len >> 8); b[1] = (byte)len; b[2] = session[0]; b[3] = session[1];
            b[10] = (byte)(lastOut >> 8); b[11] = (byte)lastOut; b[13] = (byte)(8 + data.Length);
            Encoding.ASCII.GetBytes(name, 0, 4, b, 16); data.CopyTo(b, 20);
            p = new Packet { Id = lastOut, Data = b, Sent = DateTime.UtcNow };
            flight.Add(p);
            try { sock.Send(b); } catch (SocketException) { } // se repite solo
        }
        if (!p.Done.WaitOne(1500) || p.Tries < 0) throw new DeckException("El ATEM no confirmó la orden");
    }

    static string State()
    {
        string a = Address;
        if (ready) return "";
        if (a == "") return "Conecta antes el ATEM: en el PC, icono de MiDeck junto al reloj, «Conectar ATEM»";
        if (full) return "El ATEM ya tiene demasiados programas conectados. Cierra alguno";
        return why == "" ? "Conectando con el ATEM" : why;
    }

    public static string Status() { lock (gate) return State(); }
    public static string Title(string id) { int n; Source one; lock (gate) return int.TryParse(id, out n) && sources.TryGetValue(n, out one) ? one.Name : "entrada " + id; }
    public static string OnAir { get { lock (gate) { Source one; return sources.TryGetValue(program, out one) ? one.Name : "entrada " + program; } } }
    public static string Product { get { lock (gate) return product; } }

    // Cuadros por segundo de cada formato de vídeo del ATEM, en su orden.
    static readonly double[] Rates = { 30, 25, 30, 25, 50, 60, 25, 30, 24, 24, 25, 30, 50, 60, 24, 24, 25, 30, 50, 60, 24, 24, 25, 30, 50, 60, 30, 60 };
    static byte Frames(int ms) { return (byte)Math.Max(1, Math.Min(250, Math.Round(ms * fps / 1000))); }

    // Medio segundo no siempre son cuadros justos: se dice el valor redondo si es el que corresponde.
    static int Lasts(int frames)
    {
        foreach (int ms in new[] { 500, 1000, 1500, 2000 }) if (Frames(ms) == frames) return ms;
        return (int)Math.Round(frames / fps * 10) * 100;
    }

    // Valor: cut, auto, negro, programa:N, previo:N, mezcla:N, dsk:N, key:N, estilo:N, rotulo:N (DSK con fundido),
    // macro:N, macro:parar, macro:seguir, duracion:milisegundos, barra:0 a 10000 o aux:salida:fuente.
    // sonido:N con :si, :no o :camara (abierto solo al aire), nivel:N:0 a 100 (la entrada 0 es la salida general), pip:sitio:tamaño:fuente o pip:no.
    // dsk, rotulo, key y negro admiten al final :si o :no, para que un toque repetido no lo deshaga.
    public static void Check(string v)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(v, "^(cut|auto|negro(:si|:no)?|(programa|previo|mezcla):\\d{1,5}|(dsk|rotulo|key):[1-4](:si|:no)?|estilo:[0-3]|macro:(\\d{1,3}|parar|seguir)|duracion:[1-9]\\d{1,3}|barra:\\d{1,5}|aux:[1-9]\\d?:\\d{1,5}|sonido:[1-9]\\d{0,4}(:si|:no|:camara)?|nivel:\\d{1,5}:\\d{1,3}|pip:no|pip:(aizq|ader|bizq|bder|centro):[pmg]:\\d{1,5}(:si)?)\\z")) throw new DeckException("elige qué hacer en el ATEM");
    }

    static bool Want(string[] p, int at, bool now) { return p.Length > at ? p[at] == "si" : !now; }

    public static void Do(string v)
    {
        Check(v);
        var p = v.Split(':');
        if (p[0] == "sonido" || p[0] == "nivel") { Sound(p); return; }
        if (p[0] == "pip") { Pip(p); return; }
        int n = 0; byte hi = 0, lo = 0; bool on = false, same = false, busy, old = false;
        lock (gate)
        {
            if (!ready) throw new DeckException(State());
            busy = moving;
            if (p[0] == "programa" || p[0] == "previo" || p[0] == "mezcla")
            {
                n = int.Parse(p[1]); hi = (byte)(n >> 8); lo = (byte)n;
                if (!sources.ContainsKey(n)) throw new DeckException("Este ATEM no tiene la entrada " + n);
                same = p[0] == "mezcla" && program == n;
            }
            else if (p[0] == "dsk" || p[0] == "key" || p[0] == "rotulo")
            {
                n = int.Parse(p[1]); bool now;
                if (!(p[0] == "key" ? key : dsk).TryGetValue(n, out now)) throw new DeckException("Este ATEM no tiene ese rótulo");
                on = Want(p, 2, now);
                if (p[0] == "rotulo")
                {
                    if (dskMoving.Contains(n)) throw new DeckException("Espera a que termine el fundido del rótulo");
                    same = on == now; old = firmware < 0x2001c; // hasta la versión 8 la orden era otra
                }
            }
            else if (p[0] == "macro" && int.TryParse(p[1], out n))
            {
                if (!macros.ContainsKey(n)) throw new DeckException("Esa macro no está en el ATEM");
                on = macro == n; // ya en marcha: otro toque la para
            }
            else if (p[0] == "aux")
            {
                n = int.Parse(p[2]); hi = (byte)(n >> 8); lo = (byte)n;
                if (!aux.ContainsKey(int.Parse(p[1]))) throw new DeckException("Este ATEM no tiene la salida auxiliar " + p[1]);
                if (!toAux.ContainsKey(n)) throw new DeckException("El ATEM no puede sacar esa fuente por la salida auxiliar");
            }
            else if (p[0] == "duracion") lo = Frames(int.Parse(p[1]));
            else if (p[0] == "negro") same = p.Length > 1 && (p[1] == "si") == (black || fading);
        }
        if (same) return;
        if (busy && (p[0] == "mezcla" || p[0] == "auto")) throw new DeckException("Espera a que termine la transición");
        if (p[0] == "programa") Send("CPgI", 0, 0, hi, lo);
        else if (p[0] == "previo") Send("CPvI", 0, 0, hi, lo);
        else if (p[0] == "mezcla") { Send("CPvI", 0, 0, hi, lo); Send("DAut", 0, 0, 0, 0); }
        else if (p[0] == "cut") Send("DCut", 0, 0, 0, 0);
        else if (p[0] == "auto") Send("DAut", 0, 0, 0, 0);
        else if (p[0] == "negro") Send("FtbA", 0, 0, 0, 0);
        else if (p[0] == "dsk") Send("CDsL", (byte)(n - 1), (byte)(on ? 1 : 0), 0, 0);
        else if (p[0] == "key") Send("CKOn", 0, (byte)(n - 1), (byte)(on ? 1 : 0), 0);
        else if (p[0] == "estilo") Send("CTTp", 1, 0, byte.Parse(p[1]), 0);
        else if (p[0] == "rotulo") { if (old) Send("DDsA", (byte)(n - 1), 0, 0, 0); else Send("DDsA", 1, (byte)(n - 1), (byte)(on ? 1 : 0), 0); }
        else if (p[0] == "macro")
        {
            if (p[1] == "parar" || on) Send("MAct", 0xff, 0xff, 1, 0);
            else if (p[1] == "seguir") Send("MAct", 0xff, 0xff, 4, 0);
            else Send("MAct", (byte)(n >> 8), (byte)n, 0, 0);
        }
        else if (p[0] == "aux") Send("CAuS", 1, (byte)(int.Parse(p[1]) - 1), hi, lo);
        else if (p[0] == "barra") { n = Math.Min(10000, int.Parse(p[1])); Send("CTPs", 0, 0, (byte)(n >> 8), (byte)n); }
        else if (p[0] == "duracion")
        {
            // La misma para los tres tipos: así no depende de cuál esté elegido.
            Send("CTMx", 0, lo, 0, 0);
            Send("CTDp", 1, 0, lo, 0, 0, 0, 0, 0);
            var wipe = new byte[20]; wipe[1] = 1; wipe[3] = lo; Send("CTWp", wipe);
        }
    }

    public static bool On(string v)
    {
        var p = v.Split(':'); int n = 0; bool now;
        if (p.Length > 1) int.TryParse(p[1], out n);
        lock (gate)
        {
            if (!ready) return false;
            if (p[0] == "programa" || p[0] == "mezcla") return program == n;
            if (p[0] == "previo") return preview == n;
            if (p[0] == "auto") return moving;
            if (p[0] == "sonido") { int m = Mode(n); return sound.ContainsKey(n) && (p.Length < 3 ? m == 0 : m == (p[2] == "si" ? 1 : p[2] == "no" ? 0 : 2)); }
            if (p[0] == "pip") { string at = PipNow(); return p[1] == "no" ? false : at != "" && at == p[1] + ":" + p[2] + ":" + p[3]; }
            if (p[0] == "negro") return black || fading;
            if (p[0] == "estilo") return style == n;
            if (p[0] == "macro") return p[1] != "parar" && p[1] != "seguir" && macro == n;
            if (p[0] == "aux") { int from; return p.Length > 2 && aux.TryGetValue(n, out from) && from.ToString() == p[2]; }
            if (p[0] == "duracion") return style < 3 && rates[style] == Frames(n);
            if (p[0] == "dsk" || p[0] == "rotulo") return dsk.TryGetValue(n, out now) && now;
            return p[0] == "key" && key.TryGetValue(n, out now) && now;
        }
    }

    public static Dictionary<string, object> Panel()
    {
        lock (gate)
        {
            var list = new List<object>();
            foreach (var x in sources.Values) list.Add(new Dictionary<string, object> { { "id", x.Id }, { "nombre", x.Name }, { "camara", x.Kind == 0 } });
            var outs = new List<object>(); foreach (var x in toAux.Values) outs.Add(new Dictionary<string, object> { { "id", x.Id }, { "nombre", x.Name }, { "camara", x.Kind == 0 || x.Id == 10010 } });
            var saved = new List<object>(); foreach (var x in macros) saved.Add(new Dictionary<string, object> { { "id", x.Key }, { "nombre", x.Value } });
            var buses = new List<object>(); foreach (var x in aux) buses.Add(new Dictionary<string, object> { { "id", x.Key }, { "fuente", x.Value } });
            var d = new Dictionary<string, object> { { "conectado", ready }, { "estado", State() }, { "buscando", Busy }, { "puede", Address != "" }, { "equipo", product }, { "programa", program }, { "previo", preview }, { "fuentes", list },
                { "transicion", moving }, { "estilo", style }, { "negro", black }, { "fundiendo", fading }, { "dsk", new List<bool>(dsk.Values) }, { "key", new List<bool>(key.Values) },
                { "barra", bar }, { "duracion", style < 3 && rates[style] > 0 ? (object)Lasts(rates[style]) : null }, { "macros", saved }, { "macro", macro }, { "esperando", waiting }, { "aux", buses }, { "auxfuentes", outs } };
            PanelMore(d); return d;
        }
    }

    // Para el teléfono que hace de luz junto a una cámara.
    public static Dictionary<string, object> Lights()
    {
        lock (gate)
        {
            var list = new List<object>();
            foreach (var x in sources.Values)
            {
                bool air = x.Id == program || onAir.Contains(x.Id) || moving && x.Id == preview;
                list.Add(new Dictionary<string, object> { { "id", x.Id }, { "nombre", x.Name }, { "camara", x.Kind == 0 }, { "luz", air ? "aire" : x.Id == preview || onNext.Contains(x.Id) ? "previo" : "" } });
            }
            return new Dictionary<string, object> { { "conectado", ready }, { "estado", State() }, { "fuentes", list } };
        }
    }

    // Se cortó hace un momento, sin haberlo pedido.
    public static bool Lost { get { return !Connected && Address != "" && DateTime.UtcNow.Ticks < Interlocked.Read(ref lostUntil); } }

    static IEnumerable<byte[]> Nets()
    {
        foreach (var i in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (i.OperationalStatus != OperationalStatus.Up || i.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var u in i.GetIPProperties().UnicastAddresses) if (u.Address.AddressFamily == AddressFamily.InterNetwork) yield return u.Address.GetAddressBytes();
        }
    }

    // Saluda a cada dirección de la red del PC y a la de fábrica. Contesta solo un ATEM.
    public static List<string> Search()
    {
        var found = new List<string>();
        using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
        {
            s.IOControl(-1744830452, new byte[4], null); // que una dirección sin nadie no corte la búsqueda
            s.Bind(new IPEndPoint(IPAddress.Any, 0));
            var to = new HashSet<string> { "192.168.10.240" }; if (Address != "") to.Add(Address);
#if PRUEBA
            to = new HashSet<string> { "127.0.0.1" }; // las pruebas no salen de este PC
#else
            foreach (var b in Nets()) for (int i = 1; i < 255; i++) try { to.Add(Clean(b[0] + "." + b[1] + "." + b[2] + "." + i)); } catch (DeckException) { }
#endif
            foreach (string a in to) try { s.SendTo(Hello, new IPEndPoint(IPAddress.Parse(a), Port)); } catch (SocketException) { }
            var until = DateTime.UtcNow.AddSeconds(2); var buf = new byte[2048];
            while (DateTime.UtcNow < until)
            {
                if (!s.Poll(100000, SelectMode.SelectRead)) continue;
                EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n = s.ReceiveFrom(buf, ref from);
                string who = ((IPEndPoint)from).Address.ToString();
                if (n >= 12 && (buf[0] >> 3 & 2) != 0 && !found.Contains(who)) found.Add(who);
            }
        }
        return found;
    }
}

// Conecta el ATEM: buscarlo en la red o escribir su dirección.
class AtemForm : CornerForm
{
    static AtemForm open;
    string note = ""; bool searching; DateTime until;

    public static void Go()
    {
        if (open == null) { open = new AtemForm(); open.FormClosed += delegate { open = null; }; open.Show(); }
        open.Activate();
    }

    AtemForm() : base("MiDeck: conectar ATEM")
    {
        var state = new WF.Label { AutoSize = true, UseMnemonic = false, MaximumSize = new Dr.Size(Font.Height * 24, 0), Font = new Dr.Font("Segoe UI Semibold", 12f), Margin = new WF.Padding(0, 0, 0, 12) };
        Box.Controls.Add(state);
        Box.Controls.Add(Window.Text1("1. Enciende el ATEM y conéctalo con un cable de red a este PC o al mismo router.\n2. Pulsa Buscar y luego Conectar.\n3. Si no aparece, escribe la dirección que tiene en ATEM Software Control.", Window.Soft));
        var ip = new WF.TextBox { Text = Atem.Address, Width = Font.Height * 10, Margin = new WF.Padding(0, 4, 8, 0), AccessibleName = "Dirección del ATEM" };
        var line = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 10, 0, 14) };
        line.Controls.Add(ip);
        line.Controls.Add(Window.Btn("Buscar", false, delegate
        {
            if (searching) return;
            searching = true; note = "";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<string> found; try { found = Atem.Search(); } catch (SocketException) { found = new List<string>(); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        searching = false;
                        if (found.Count == 0) { note = "No aparece ningún ATEM. Mira que esté encendido y en la misma red que este PC. De fábrica usa 192.168.10.240, que suele ser otra red: se cambia por USB con ATEM Setup."; return; }
                        ip.Text = found[0]; note = found.Count == 1 ? "Encontrado en " + found[0] + ". Pulsa Conectar." : "Hay varios: " + string.Join(", ", found.ToArray()) + ". Escribe el que quieras.";
                    });
                }
                catch (InvalidOperationException) { } // se cerró la ventana
            });
        }));
        Box.Controls.Add(line);
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0) };
        var go = Window.Btn("Conectar", true, delegate
        {
            note = "";
            try { string a = Atem.Clean(ip.Text); Program.SaveAtem(a); ip.Text = a; note = a == "" ? "El ATEM queda desconectado." : ""; }
            catch (DeckException e) { note = e.Message + "."; return; }
            catch (Exception) { note = "No se pudo guardar. Inténtalo otra vez."; return; }
            until = DateTime.UtcNow.AddSeconds(4);
            Atem.Retry();
        });
        row.Controls.Add(go);
        row.Controls.Add(Window.Btn("Cerrar", false, delegate { Close(); }));
        Box.Controls.Add(row);
        AcceptButton = go;
        var mine = new WF.CheckBox { Text = "Mostrar en el teléfono la página «Mi ATEM»", AutoSize = true, Checked = AtemPage.Shown, Margin = new WF.Padding(0, 14, 0, 0) };
        // Click y no CheckedChanged: la casilla también cambia sola al conectar.
        mine.Click += delegate
        {
            try { Program.SaveAtem("pagina", mine.Checked); note = ""; }
            catch (Exception) { note = "No se pudo guardar. Inténtalo otra vez."; }
        };
        Box.Controls.Add(mine);

        Action draw = delegate
        {
            mine.Enabled = Atem.Address != ""; if (mine.Checked != AtemPage.Shown) mine.Checked = AtemPage.Shown;
            string a = Atem.Address, s = Atem.Status(), t = searching ? "Buscando…" : note != "" ? note
                : a == "" ? "Falta la dirección del ATEM."
                : s == "" ? "Conectado: " + (Atem.Product == "" ? "ATEM" : Atem.Product) + (Atem.Place == a ? "" : ", en " + Atem.Place) + (AtemPage.Shown ? ". Ya sale en el teléfono, en la página «Mi ATEM»." : "")
                : DateTime.UtcNow < until ? "Conectando…"
                : s + ".";
            if (state.Text != t) state.Text = t;
            state.ForeColor = s == "" && note == "" && !searching ? Dr.Color.FromArgb(62, 207, 142) : Dr.Color.FromArgb(255, 196, 87);
        };
        draw();
        var timer = new WF.Timer { Interval = 300, Enabled = true };
        timer.Tick += delegate { draw(); };
        Disposed += delegate { timer.Dispose(); };
        Shown += delegate { ip.Focus(); };
    }
}

// Mando de Xbox virtual, con el controlador ViGEmBus si el dueño lo ha instalado en Windows. Se habla con él directamente.
class XPad : IDisposable
{
    public Action<int> Shake; // el juego hace vibrar el mando: fuerza de 0 a 255
#if PRUEBA
    static string Dir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
    public static bool Ready { get { return File.Exists(Path.Combine(Dir, "falso-xbox.txt")); } }
    public XPad() { if (!Ready) throw new DeckException(Missing); }
    public void Send(int buttons, int lt, int rt, int lx, int ly, int rx, int ry)
    {
        File.AppendAllText(Path.Combine(Dir, "control.log"), "x" + buttons.ToString("x") + "," + lt + "," + rt + "," + lx + "," + ly + "," + rx + "," + ry + " ");
        if (Shake != null) Shake(buttons == 0x8000 ? 200 : 0);
    }
    public void Dispose() { File.AppendAllText(Path.Combine(Dir, "control.log"), "xfuera "); }
#else
    static Guid Bus = new Guid(0x96E42B22, 0xF5E9, 0x42F8, 0xB0, 0x43, 0xED, 0x0F, 0x93, 0x2F, 0x01, 0x4F);
    [StructLayout(LayoutKind.Sequential)] struct Face { public int Size; public Guid Class; public int Flags; public IntPtr Extra; }
    [DllImport("setupapi.dll")] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int flags);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid g, int index, ref Face f);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref Face f, IntPtr detail, int size, out int need, IntPtr info);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, int share, IntPtr sec, int how, uint flags, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] i, int il, IntPtr o, int ol, out int n, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out int n, bool wait);
    [DllImport("kernel32.dll")] static extern bool CancelIoEx(IntPtr h, IntPtr ov);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    static readonly IntPtr None = new IntPtr(-1);
    readonly IntPtr bus; int serial; volatile bool over; Thread ear; byte[] last;

    static string Find()
    {
        var set = SetupDiGetClassDevs(ref Bus, IntPtr.Zero, IntPtr.Zero, 0x12); if (set == None) return null; // presentes, por interfaz
        try
        {
            var f = new Face(); f.Size = Marshal.SizeOf(typeof(Face));
            if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref Bus, 0, ref f)) return null;
            int need; SetupDiGetDeviceInterfaceDetail(set, ref f, IntPtr.Zero, 0, out need, IntPtr.Zero); if (need < 8) return null;
            var mem = Marshal.AllocHGlobal(need);
            try { Marshal.WriteInt32(mem, IntPtr.Size == 8 ? 8 : 6); return SetupDiGetDeviceInterfaceDetail(set, ref f, mem, need, out need, IntPtr.Zero) ? Marshal.PtrToStringUni(new IntPtr(mem.ToInt64() + 4)) : null; }
            finally { Marshal.FreeHGlobal(mem); }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    public static bool Ready { get { try { return Find() != null; } catch (Exception) { return false; } } }

    // Cada petición lleva delante su tamaño y el número del mando. Con back, la respuesta vuelve en los mismos bytes.
    bool Ask(uint code, byte[] b, bool back)
    {
        BitConverter.GetBytes(b.Length).CopyTo(b, 0);
        using (var done = new ManualResetEvent(false))
        {
            var ov = Marshal.AllocHGlobal(64); var o = Marshal.AllocHGlobal(b.Length);
            try
            {
                for (int i = 0; i < 64; i += 4) Marshal.WriteInt32(ov, i, 0);
                Marshal.WriteIntPtr(ov, IntPtr.Size == 8 ? 24 : 16, done.SafeWaitHandle.DangerousGetHandle());
                int n; var pin = GCHandle.Alloc(b, GCHandleType.Pinned);
                try
                {
                    if (!DeviceIoControl(bus, code, b, b.Length, back ? o : IntPtr.Zero, back ? b.Length : 0, out n, ov) && (Marshal.GetLastWin32Error() != 997 || !GetOverlappedResult(bus, ov, out n, true))) return false;
                }
                finally { pin.Free(); }
                if (back) Marshal.Copy(o, b, 0, b.Length);
                return true;
            }
            finally { Marshal.FreeHGlobal(ov); Marshal.FreeHGlobal(o); }
        }
    }

    byte[] Mail(int size) { var b = new byte[size]; BitConverter.GetBytes(serial).CopyTo(b, 4); return b; }

    public XPad()
    {
        string path = Find(); if (path == null) throw new DeckException(Missing);
        bus = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0xE0000080, IntPtr.Zero);
        if (bus == None) throw new DeckException("Windows no deja usar el mando de Xbox virtual. Reinicia el PC.");
        serial = 1; // en esta petición, ese sitio lleva la versión del protocolo
        bool ok = Ask(0x2AA00C, Mail(8), false);
        if (ok) { ok = false; for (serial = 1; serial <= 64 && !ok; serial++) if (Ask(0x2AA004, Mail(16), false)) { ok = true; break; } }
        if (!ok) { CloseHandle(bus); throw new DeckException("No se pudo crear el mando de Xbox virtual. Puede que haya demasiados mandos."); }
        Ask(0x2AA010, Mail(8), false); // espera a que Windows lo reconozca; las versiones antiguas no lo tienen
        ear = new Thread(delegate()
        {
            while (!over)
            {
                var b = Mail(12);
                if (!Ask(0x2AE804, b, true)) { if (over) return; Thread.Sleep(300); continue; }
                var s = Shake; if (s != null) s(Math.Max(b[8], b[9]));
            }
        }) { IsBackground = true }; ear.Start();
    }

    public void Send(int buttons, int lt, int rt, int lx, int ly, int rx, int ry)
    {
        var b = Mail(20); BitConverter.GetBytes((ushort)buttons).CopyTo(b, 8); b[10] = (byte)lt; b[11] = (byte)rt;
        BitConverter.GetBytes((short)lx).CopyTo(b, 12); BitConverter.GetBytes((short)ly).CopyTo(b, 14); BitConverter.GetBytes((short)rx).CopyTo(b, 16); BitConverter.GetBytes((short)ry).CopyTo(b, 18);
        if (last != null && last.SequenceEqual(b)) return;
        last = (byte[])b.Clone(); Ask(0x2AA808, b, false);
    }

    public void Dispose()
    {
        if (over) return; over = true; Shake = null;
        Ask(0x2AA008, Mail(8), false); CancelIoEx(bus, IntPtr.Zero);
        if (ear.Join(2000)) CloseHandle(bus);
    }
#endif
    const string Missing = "Falta el controlador del mando de Xbox en este PC. El editor explica cómo instalarlo.";
}

// Mando de juegos: el teléfono manda qué botones aprieta y aquí se convierten en teclas y ratón, que entiende cualquier juego de PC.
// Solo puede pulsar las teclas que el dueño eligió en el editor.
class Gamepad
{
    static readonly string[] Names = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "L3", "R3", "VISTA", "MENU", "ARR", "ABA", "IZQ", "DER" };
    static readonly string[] Clicks = { "Clic", "ClicDer", "ClicCentral", "RuedaArriba", "RuedaAbajo" };
    static readonly string[][] Sticks = { new[] { "W", "S", "A", "D" }, new[] { "Arriba", "Abajo", "Izquierda", "Derecha" } };
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);

    readonly Dictionary<string, string> map;
    readonly HashSet<string> on = new HashSet<string>();               // botones del mando apretados
    readonly Dictionary<string, int> down = new Dictionary<string, int>(); // dos botones pueden compartir tecla

    // El movimiento llega a golpes, al ritmo de la Wi-Fi. Un hilo lo reparte en pasos pequeños para que la cámara no dé tirones.
    readonly object gate = new object();
    readonly AutoResetEvent wake = new AutoResetEvent(false);
    Thread hand; bool over, steer;
    double px, py, left, soft;           // lo que falta por mover, en cuántos milisegundos, y la suavidad elegida
    double vx, vy, nx, ny, fx, fy;       // velocidad pedida y actual en puntos por segundo, y la fracción de punto pendiente
    int turn; double beat;               // dirección gradual, de -100 a 100
    long told;                           // cuándo se repitió la velocidad: si el teléfono calla, la cámara se para
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int what, uint[] data, int size);

    // Disparo repetido y teclas seguidas
    readonly Dictionary<string, double> rapid = new Dictionary<string, double>();
    readonly HashSet<string> firing = new HashSet<string>();
    readonly Queue<KeyValuePair<string, bool>> line = new Queue<KeyValuePair<string, bool>>(); double gap;
    // Mando de Xbox: bits de cada botón en el orden de Names; los gatillos van aparte.
    static readonly int[] Bits = { 0x1000, 0x2000, 0x4000, 0x8000, 0x100, 0x200, 0, 0, 0x40, 0x80, 0x20, 0x10, 1, 2, 4, 8 };
    readonly XPad pad; readonly int[] axes = new int[4]; int bits, lt, rt;
    public Action<int> Shake { set { if (pad != null) pad.Shake = value; } }
    public bool Xbox { get { return pad != null; } }

    public Gamepad(object value) { map = Read(value); if (Get("modo") == "xbox") pad = new XPad(); }

    string Get(string k) { string v; return map.TryGetValue(k, out v) ? v : ""; }
    void Report() { pad.Send(bits, lt, rt, axes[0], axes[1], axes[2], axes[3]); }

    bool Busy { get { return left > 0 || vx != 0 || vy != 0 || turn != 0 || rapid.Count > 0 || line.Count > 0; } }

    void Stir()
    {
        if (hand == null) { hand = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; hand.Start(); }
        wake.Set();
    }

    void Run()
    {
        // Windows 11 frena los relojes de los programas sin ventana a la vista: se le pide que aquí no.
        try { SetProcessInformation(Process.GetCurrentProcess().Handle, 4, new uint[] { 1, 5, 0 }, 12); } catch (Exception) { }
        timeBeginPeriod(1);
        try
        {
            bool busy = false; double last = 0;
            while (true)
            {
                wake.WaitOne(busy ? 4 : -1);
                double now = Clock.Elapsed.TotalMilliseconds, dt = busy ? Math.Min(30, now - last) : 4; last = now;
                lock (gate) { if (over) return; Step(dt); busy = Busy; }
            }
        }
        finally { timeEndPeriod(1); }
    }

    void Step(double dt)
    {
        if (left > 0)
        {
            double part = Math.Min(1, dt / left); left -= dt;
            fx += px * part; fy += py * part; px -= px * part; py -= py * part;
        }
        if (vx != 0 || vy != 0)
        {
            if (Clock.ElapsedMilliseconds - told > 350) vx = vy = nx = ny = 0;
            double ease = Math.Min(1, dt / 25); nx += (vx - nx) * ease; ny += (vy - ny) * ease;
            fx += nx * dt / 1000; fy += ny * dt / 1000;
        }
        // Al repartir quedan restos como 0,9999: sin este margen se perdería un punto.
        int x = (int)(fx + Math.Sign(fx) * 1e-6), y = (int)(fy + Math.Sign(fy) * 1e-6); fx -= x; fy -= y; Move(x, y);
        // Diez veces por segundo, la mitad del tiempo apretado: más deprisa, muchos juegos se saltan pulsaciones.
        foreach (var id in new List<string>(rapid.Keys)) { rapid[id] = (rapid[id] + dt) % 100; Fire(id, rapid[id] < 50); }
        gap -= dt;
        if (line.Count > 0 && gap <= 0) { var one = line.Dequeue(); Set(one.Key, one.Value); gap = 40; }
        if (turn != 0)
        {
            // Una tecla está apretada o no: para girar un poco se aprieta parte del tiempo.
            beat = (beat + dt) % 100; bool on = Math.Abs(turn) >= 90 || beat < Math.Abs(turn);
            Side(on ? turn : 0);
        }
    }

    void Side(int way) { var keys = Sticks[map["izq"] == "wasd" ? 0 : 1]; Button("L2", keys[2], way < 0); Button("L3", keys[3], way > 0); }

    static void Move(int x, int y)
    {
        if (x == 0 && y == 0) return;
#if PRUEBA
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "control.log"), "m" + x + "," + y + " ");
#else
        mouse_event(1, x, y, 0, UIntPtr.Zero);
#endif
    }

    static bool Pair(string a, int top, out int x, out int y)
    {
        var p = a.Split(','); x = y = 0;
        if (p.Length != 2 || !int.TryParse(p[0], out x) || !int.TryParse(p[1], out y)) return false;
        x = Math.Max(-top, Math.Min(top, x)); y = Math.Max(-top, Math.Min(top, y)); return true;
    }

    static Dictionary<string, string> Read(object value)
    {
        var list = value as System.Collections.IEnumerable; var res = new Dictionary<string, string>();
        if (list == null || value is string) throw new DeckException("elige los controles del mando");
        foreach (var o in list)
        {
            string s = o as string ?? ""; int i = s.IndexOf(':'); if (i < 1) throw new DeckException("un control del mando no es válido");
            string k = s.Substring(0, i), v = s.Substring(i + 1);
            if (res.ContainsKey(k)) throw new DeckException("un control del mando está repetido");
            if (k == "izq") { if (v != "wasd" && v != "flechas" && v != "no") throw new DeckException("elige las teclas del joystick izquierdo"); }
            else if (k == "der") { if (v != "raton" && v != "flechas" && v != "wasd" && v != "no") throw new DeckException("elige qué hace el joystick derecho"); }
            else if (k == "juego") { if (v != "" && (v.Length > 80 || !v.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || v.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) throw new DeckException("escribe el programa del juego, como juego.exe"); }
            else if (k == "estilo") { if (v != "" && v != "volante") throw new DeckException("ese estilo de mando no existe"); }
            else if (k == "modo") { if (v != "" && v != "xbox") throw new DeckException("ese tipo de mando no existe"); }
            else if (k[0] == 'n' && IsKey(k.Substring(1))) { if (v.Length > 14) throw new DeckException("los nombres de los controles tienen 14 letras como mucho"); }
            else if (k[0] == 'f' && Array.IndexOf(Names, k.Substring(1)) >= 0) { if (v != "" && v != "fijo" && v != "turbo") throw new DeckException("elige cómo funciona el botón"); }
            else if (!IsKey(k)) throw new DeckException("un control del mando no es válido");
            else if (v == "Circulo") { if (k[0] == 'r') throw new DeckException("el círculo no puede abrir otro círculo"); }
            else foreach (var one in Steps(v)) if (one != "" && Array.IndexOf(Clicks, one) < 0) Keys.Parse(one);
            res[k] = v;
        }
        if (!res.ContainsKey("izq") || !res.ContainsKey("der")) throw new DeckException("elige los controles del mando");
        return res;
    }

    // Los ocho huecos del círculo de opciones se llaman r1 a r8.
    static bool IsKey(string k) { return Array.IndexOf(Names, k) >= 0 || (k.Length == 2 && k[0] == 'r' && k[1] >= '1' && k[1] <= '8'); }

    // Varias teclas seguidas: "Q > E > Ctrl+R".
    static string[] Steps(string v)
    {
        if (v.IndexOf('>') < 0) return new[] { v };
        var p = v.Split('>').Select(x => x.Trim()).ToArray();
        if (p.Length > 8 || p.Any(x => x == "")) throw new DeckException("las teclas seguidas se escriben como Q > E > R, ocho como mucho");
        return p;
    }

    // Mando que se abre solo con el programa que está delante: el número de su botón, o -1.
    public static int For(List<Dictionary<string, object>> buttons)
    {
        string exe = null;
        for (int i = 0; i < buttons.Count; i++)
        {
            object v; if (Json.Str(buttons[i], "tipo") != "mando" || !buttons[i].TryGetValue("valor", out v) || !(v is System.Collections.IEnumerable) || v is string) continue;
            foreach (var o in (System.Collections.IEnumerable)v)
            {
                string s = o as string; if (s == null || !s.StartsWith("juego:") || s.Length < 7) continue;
                if (exe == null) exe = Front.Exe();
                if (string.Equals(s.Substring(6), exe, StringComparison.OrdinalIgnoreCase)) return i;
            }
        }
        return -1;
    }

    public static void Check(object value) { Read(value); }
    public static string Key(object value) { return Program.Hash(Json.Write(value)); }

    // Lo que necesita el teléfono para dibujarlo.
    public static object Open(Dictionary<string, object> b)
    {
        object v; b.TryGetValue("valor", out v);
        string kind; if (Read(v).TryGetValue("modo", out kind) && kind == "xbox" && !XPad.Ready) throw new DeckException("Falta el controlador del mando de Xbox en este PC. El editor explica cómo instalarlo.");
        var d = new Dictionary<string, object>(); foreach (var k in Read(v)) d[k.Key] = k.Value;
        return new Dictionary<string, object> { { "mando", new Dictionary<string, object> { { "clave", Key(v) }, { "titulo", Json.Str(b, "texto") }, { "controles", d } } } };
    }

    void Set(string what, bool press)
    {
        if (string.IsNullOrEmpty(what)) return;
        if (what[0] == '@')
        {
            string b = what.Substring(1);
            if (b == "LT") lt = press ? 255 : 0; else if (b == "RT") rt = press ? 255 : 0;
            else { int bit = Bits[Array.IndexOf(Names, b)]; bits = press ? bits | bit : bits & (-1 ^ bit); }
            Report(); return;
        }
        int n; down.TryGetValue(what, out n);
        n = press ? n + 1 : n - 1; if (n < 0) return;
        down[what] = n;
        if (press ? n != 1 : n != 0) return;
#if PRUEBA
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "control.log"), (press ? "+" : "-") + what + " "); // las pruebas no pulsan nada
#else
        if (what == "Clic") mouse_event(press ? 2u : 4u, 0, 0, 0, UIntPtr.Zero);
        else if (what == "ClicDer") mouse_event(press ? 8u : 16u, 0, 0, 0, UIntPtr.Zero);
        else if (what == "ClicCentral") mouse_event(press ? 0x20u : 0x40u, 0, 0, 0, UIntPtr.Zero);
        else if (what.StartsWith("Rueda")) { if (press) mouse_event(0x800, 0, 0, what == "RuedaArriba" ? 120 : -120, UIntPtr.Zero); }
        else Keys.Hold(what, press);
#endif
    }

    void Button(string id, string what, bool press) { if (press ? on.Add(id) : on.Remove(id)) Set(what, press); }

    void Fire(string id, bool press) { if (press ? firing.Add(id) : firing.Remove(id)) Set(What(id), press); }
    string What(string id) { return pad != null ? "@" + id : Get(id); }

    void Tap(string id, bool press)
    {
        string what = What(id);
        if (what.IndexOf('>') > 0)
        {
            // Repetirlo antes de que acabe no lo acumula.
            if (press && on.Add(id)) { if (line.Count == 0) { foreach (var k in Steps(what)) { line.Enqueue(new KeyValuePair<string, bool>(k, true)); line.Enqueue(new KeyValuePair<string, bool>(k, false)); } gap = 0; Stir(); } }
            else if (!press) on.Remove(id);
        }
        else if (Get("f" + id) == "turbo")
        {
            if (press && !rapid.ContainsKey(id)) { rapid[id] = 0; Fire(id, true); Stir(); }
            else if (!press && rapid.Remove(id)) Fire(id, false);
        }
        else Button(id, what, press);
    }

    // +A apretar, -A soltar, L5 y R5 direcciones de cada joystick (1 arriba, 2 abajo, 4 izquierda, 8 derecha), m mover la cámara, v girarla a una velocidad,
    // s milisegundos en que se reparte cada movimiento, g dirección gradual (gno la quita), 0 soltar todo.
    public void Take(string t) { if (t != "") lock (gate) Do(t); }

    void Do(string t)
    {
        string a = t.Substring(1); int n;
        if (t[0] == '+' || t[0] == '-')
        {
            if (pad != null ? Array.IndexOf(Names, a) >= 0 : IsKey(a) && Get(a) != "Circulo") Tap(a, t[0] == '+');
        }
        else if (t == "0") Free();
        else if (pad != null)
        {
            // Joysticks de verdad: de -100 a 100, con el eje vertical hacia arriba.
            int x, y; if ((t[0] != 'l' && t[0] != 'r') || !Pair(a, 100, out x, out y)) return;
            int i = t[0] == 'l' ? 0 : 2; axes[i] = x * 32767 / 100; axes[i + 1] = -y * 32767 / 100; Report();
        }
        else if ((t[0] == 'L' || t[0] == 'R') && int.TryParse(a, out n))
        {
            string set = map[t[0] == 'L' ? "izq" : "der"]; if (set == "raton" || set == "no") return;
            var keys = Sticks[set == "wasd" ? 0 : 1];
            for (int i = 0; i < (steer && t[0] == 'L' ? 2 : 4); i++) Button(t[0].ToString() + i, keys[i], (n & 1 << i) != 0);
        }
        else if (t[0] == 'm' && map["der"] == "raton")
        {
            int x, y; if (!Pair(a, 1000, out x, out y)) return;
            if (soft <= 0) Move(x, y); else { px += x; py += y; left = soft; Stir(); }
        }
        else if (t[0] == 'v' && map["der"] == "raton")
        {
            int x, y; if (!Pair(a, 20000, out x, out y)) return;
            vx = x; vy = y; told = Clock.ElapsedMilliseconds; if (x == 0 && y == 0) nx = ny = 0; else Stir();
        }
        else if (t[0] == 's' && int.TryParse(a, out n)) soft = Math.Max(0, Math.Min(40, n));
        else if (t[0] == 'g' && map["izq"] != "no")
        {
            bool was = steer; steer = int.TryParse(a, out n); if (!steer && !was) return;
            int before = turn; turn = steer ? Math.Max(-100, Math.Min(100, n)) : 0;
            if (turn == 0) Side(0); else { if (Math.Sign(before) != Math.Sign(turn)) { beat = 0; Side(turn); } Stir(); }
        }
    }

    public void Free()
    {
        lock (gate)
        {
            px = py = left = vx = vy = nx = ny = fx = fy = 0; turn = 0; on.Clear(); rapid.Clear(); firing.Clear(); line.Clear();
            if (pad != null) { bits = lt = rt = 0; Array.Clear(axes, 0, 4); Report(); return; }
            foreach (var k in new List<string>(down.Keys)) if (down[k] > 0) { down[k] = 1; Set(k, false); }
        }
    }

    public void End() { lock (gate) { if (over) return; over = true; Free(); } wake.Set(); if (pad != null) pad.Dispose(); }
}

// Ventanas abiertas, como en Alt+Tab, para cambiar entre ellas desde el teléfono.
static class Wins
{
    delegate bool EnumProc(IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, uint how);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w, int how);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, uint m, IntPtr a, IntPtr b);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w, int a, out int v, int size);

    class One { public IntPtr W; public string Title, Path; }

    static List<One> All()
    {
        var res = new List<One>();
        EnumWindows(delegate(IntPtr w, IntPtr l)
        {
            int ex = GetWindowLong(w, -20), cloaked;
            if (!IsWindowVisible(w) || (ex & 0x80) != 0) return true; // ventanas de herramientas
            if (GetWindow(w, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true; // diálogos de otra ventana
            if (DwmGetWindowAttribute(w, 14, out cloaked, 4) == 0 && cloaked != 0) return true; // apps suspendidas u otros escritorios
            var s = new StringBuilder(300);
            if (GetWindowText(w, s, 300) == 0) return true;
            var c = new StringBuilder(100); GetClassName(w, c, 100);
            if (c.ToString() == "Progman") return true;
            uint pid; GetWindowThreadProcessId(w, out pid);
            res.Add(new One { W = w, Title = s.ToString(), Path = Front.PathOf(pid) });
            return true;
        }, IntPtr.Zero);
        return res;
    }

    static string Exe(One o)
    {
        string n = o.Path == "" ? "" : Path.GetFileNameWithoutExtension(o.Path);
        return n == "ApplicationFrameHost" ? "" : n;
    }

    public static List<object> List()
    {
        var all = All();
        IntPtr front = GetForegroundWindow();
        // Orden fijo: si cambiara al activar una ventana, los botones se moverían bajo el dedo.
        all.Sort((a, b) => { int k = string.Compare(Exe(a), Exe(b), StringComparison.CurrentCultureIgnoreCase); return k != 0 ? k : a.W.ToInt64().CompareTo(b.W.ToInt64()); });
        return all.ConvertAll(o => (object)new Dictionary<string, object> { { "id", o.W.ToInt64().ToString() }, { "titulo", o.Title }, { "programa", Exe(o) }, { "activa", o.W == front }, { "minimizada", IsIconic(o.W) } });
    }

    static One Find(string id)
    {
        var o = All().Find(x => x.W.ToInt64().ToString() == id);
        if (o == null) throw new DeckException("Esa ventana ya no está abierta");
        return o;
    }

    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr w);

    // Programas con ventana, y si alguna no responde.
    public static Dictionary<string, bool> Programs()
    {
        var res = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in All()) if (o.Path != "") { bool h; res.TryGetValue(o.Path, out h); res[o.Path] = h || IsHungAppWindow(o.W); }
        return res;
    }

    public static string Icon(string id) { return Icons.Get(Find(id).Path); }

    // Ventana de un navegador que enseña esa página, o vacío. La que está delante tiene preferencia: EnumWindows va de delante atrás.
    public static string Tab(string title, string[] programs)
    {
        var o = All().Find(x => x.Title.IndexOf(title, StringComparison.OrdinalIgnoreCase) >= 0 && Array.IndexOf(programs, Exe(x).ToLowerInvariant()) >= 0);
        return o == null ? "" : o.W.ToInt64().ToString();
    }

    public static void Do(string what, string id)
    {
        IntPtr w = Find(id).W;
        bool ok = true;
        if (what == "cerrar") ok = PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero);
        else if (what == "minimizar") ok = ShowWindowAsync(w, 6);
        else
        {
            if (IsIconic(w)) ShowWindowAsync(w, 9);
            // Windows solo deja cambiar de ventana a quien envió la última entrada: esta no hace nada más.
            Keys.Nudge();
            for (int i = 0; i < 10 && GetForegroundWindow() != w; i++) { SetForegroundWindow(w); Thread.Sleep(30); }
            ok = GetForegroundWindow() == w;
        }
        if (!ok) throw new DeckException("Windows no dejó cambiar esa ventana");
    }
}

// Acciones automáticas: al abrir o cerrar un programa, o a una hora. Dicen el estado que se quiere
// (silenciar, no "cambiar"), porque nadie mira el resultado cuando se ejecutan.
static class Auto
{
    static readonly string[] Plain = { "grabar", "parar", "repeticion", "silenciarmic", "activarmic", "silenciar", "sonido", "avisos", "avisossi", "bloquear", "suspender", "apagar" };
    static readonly string[] FromObs = { "graba", "nograba", "emite", "noemite", "escenaobs", "camaraatem" };
    static readonly Dictionary<string, Queue<DateTime>> recent = new Dictionary<string, Queue<DateTime>>();
    static readonly Dictionary<string, string> results = new Dictionary<string, string>();
    static readonly Dictionary<string, bool> known = new Dictionary<string, bool>();
    static readonly Dictionary<string, int> missing = new Dictionary<string, int>();

    static string Exe(Dictionary<string, object> a) { return Json.Str(a, "programa").Trim().ToLowerInvariant(); }

    public static void Check(Dictionary<string, object> a)
    {
        string when = Json.Str(a, "cuando"), what = Json.Str(a, "tipo"), exe = Exe(a);
        TimeSpan t; int n; object v;
        if (when == "hora")
        {
            if (!Time(a, out t)) throw new DeckException("elige la hora");
            if (Json.Str(a, "dias") == "ninguno") throw new DeckException("elige algún día");
        }
        else if (Array.IndexOf(FromObs, when) >= 0) { if (when == "escenaobs" && Json.Str(a, "escena").Trim() == "") throw new DeckException("elige la escena de OBS que la activa"); if (when == "camaraatem" && !int.TryParse(Json.Str(a, "entrada"), out n)) throw new DeckException("elige la cámara del ATEM que la activa"); }
        else if (when != "abre" && when != "cierra") throw new DeckException("elige cuándo se ejecuta");
        else if (!exe.EndsWith(".exe") || exe.Length < 5 || exe.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new DeckException("elige el programa, por ejemplo obs64.exe");
        a.TryGetValue("valor", out v);
        if (what == "abrir" || what == "macro" || what == "audio" || what == "atem" || what == "repite" || what == "bajamusica" || what == "perfil") { Program.CheckAction(what, v); return; }
        if (what == "escena") { if (Json.Str(a, "valor").Trim() == "") throw new DeckException("falta el nombre de la escena"); return; }
        if (what == "volumen") { if (!int.TryParse(Json.Str(a, "valor"), out n) || n < 0 || n > 100) throw new DeckException("el volumen va de 0 a 100"); return; }
        if (Array.IndexOf(Plain, what) < 0) throw new DeckException("elige qué hacer");
    }

    static bool Time(Dictionary<string, object> a, out TimeSpan t)
    {
        t = TimeSpan.Zero;
        string h = Json.Str(a, "hora");
        return h.Length == 5 && TimeSpan.TryParseExact(h, "hh\\:mm", System.Globalization.CultureInfo.InvariantCulture, out t);
    }

    // Días como números del 1 (lunes) al 7 (domingo). Vacío, todos.
    static bool Today(Dictionary<string, object> a, DateTime d)
    {
        string days = Json.Str(a, "dias");
        return days == "" || days.Contains((d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek).ToString());
    }

    public static void Loop()
    {
        var before = DateTime.Now;
        for (int turn = 0; ; turn++)
        {
            Thread.Sleep(1000);
            var now = DateTime.Now;
            try
            {
                var rules = Program.Autos().FindAll(a => Json.Str(a, "activa") == "True");
                foreach (var a in rules)
                {
                    TimeSpan t;
                    if (Json.Str(a, "cuando") != "hora" || !Time(a, out t)) continue;
                    var at = now.Date + t;
                    // Si el PC estaba suspendido a esa hora, no se ejecuta tarde.
                    if (before < at && now >= at && now - at < TimeSpan.FromMinutes(2) && Today(a, now)) Fire(a);
                }
                if (turn % 2 == 0) Watch(rules.FindAll(a => Json.Str(a, "cuando") == "abre" || Json.Str(a, "cuando") == "cierra"));
            }
            catch (Exception e) { Program.Log("Acciones automáticas: " + e.Message); }
            before = now;
        }
    }

    static void Watch(List<Dictionary<string, object>> rules)
    {
        if (rules.Count == 0) { known.Clear(); missing.Clear(); return; }
        var open = new HashSet<string>();
        foreach (var p in Process.GetProcesses()) using (p) open.Add(p.ProcessName.ToLowerInvariant() + ".exe");
        var names = new HashSet<string>(rules.ConvertAll(a => Exe(a)));
        foreach (string old in new List<string>(known.Keys)) if (!names.Contains(old)) known.Remove(old);
        foreach (string name in names)
        {
            bool on = open.Contains(name), was;
            // La primera vez solo se apunta: lo que ya estaba abierto no cuenta como recién abierto.
            if (!known.TryGetValue(name, out was)) { known[name] = on; missing[name] = 0; continue; }
            if (on) missing[name] = 0;
            if (on == was) continue;
            // Algunos programas se cierran y vuelven a abrirse solos al arrancar.
            if (!on && ++missing[name] < 2) continue;
            known[name] = on;
            foreach (var a in rules) if (Exe(a) == name && Json.Str(a, "cuando") == (on ? "abre" : "cierra")) Fire(a);
        }
    }

    public static bool WantsScenes { get { return Program.Autos().Exists(a => Json.Str(a, "activa") == "True" && Json.Str(a, "cuando") == "escenaobs"); } }

    // Algo ha cambiado en OBS o en el ATEM.
    public static void Happened(string when, string scene)
    {
        foreach (var a in Program.Autos())
        {
            if (Json.Str(a, "activa") != "True" || Json.Str(a, "cuando") != when || (when == "escenaobs" && Json.Str(a, "escena") != scene) || (when == "camaraatem" && Json.Str(a, "entrada") != scene)) continue;
            // Dos acciones que cambian de escena podrían llamarse una a otra sin fin.
            string id = Json.Str(a, "id"); Queue<DateTime> q; bool many;
            lock (recent)
            {
                if (!recent.TryGetValue(id, out q)) recent[id] = q = new Queue<DateTime>();
                while (q.Count > 0 && (DateTime.UtcNow - q.Peek()).TotalSeconds > 10) q.Dequeue();
                many = q.Count >= 5; if (!many) q.Enqueue(DateTime.UtcNow);
            }
            if (many) { lock (results) results[id] = DateTime.Now.ToString("dd'/'MM HH:mm") + ", parada porque se repetía sin fin"; Program.Log("Acción automática parada: se repetía sin fin."); continue; }
            Fire(a);
        }
    }

    static void Fire(Dictionary<string, object> a)
    {
        new Thread(delegate()
        {
            string end = Json.Str(a, "tipo") == "apagar" || Json.Str(a, "tipo") == "suspender" ? "cuenta atrás iniciada" : "hecho";
            try { Do(a, 40); }
            catch (DeckException e) { end = e.Message; }
            catch (Exception e) { end = "no se pudo: " + e.Message; }
            Program.Log("Acción automática (" + Json.Str(a, "tipo") + "): " + end);
            lock (results) results[Json.Str(a, "id")] = DateTime.Now.ToString("dd'/'MM HH:mm") + ", " + end;
        }) { IsBackground = true }.Start();
    }

    public static Dictionary<string, string> Results() { lock (results) return new Dictionary<string, string>(results); }

    // "wait" son los segundos que se espera a OBS: al abrirlo tarda un poco en aceptar órdenes.
    public static void Do(Dictionary<string, object> a, int wait)
    {
        string what = Json.Str(a, "tipo"), v = Json.Str(a, "valor");
        if (what == "escena" || what == "grabar" || what == "parar" || what == "repeticion")
        {
            var end = DateTime.UtcNow.AddSeconds(wait);
            while (true)
            {
                try { Program.Obs.Set(what == "parar" ? "grabar" : what, v, what == "parar" ? 0 : 1, 0); return; }
                catch (DeckException) { if (DateTime.UtcNow >= end) throw; }
                Thread.Sleep(2000);
            }
        }
        if (what == "silenciarmic" || what == "activarmic") Mute(true, what == "silenciarmic");
        else if (what == "silenciar" || what == "sonido") Mute(false, what == "silenciar");
        else if (what == "avisos" || what == "avisossi") Audio.MuteSystem(what == "avisos");
        else if (what == "volumen") Audio.SetVolume(int.Parse(v));
        else if (what == "audio") Sounds.Play(v, true);
        else if (what == "suspender" || what == "apagar") Power.Start(what);
        else { object raw; a.TryGetValue("valor", out raw); Program.Run(what, raw); }
    }

    static void Mute(bool mic, bool on) { if (Audio.Muted(mic) != on) Audio.ToggleMute(mic); }
}

// Suspender, reiniciar y apagar, con una cuenta atrás que se puede cancelar en el PC o en el teléfono.
static class Power
{
    static readonly object gate = new object();
    static string pending = "";
    static DateTime at;
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr w, uint m, IntPtr a, IntPtr b);

    public static readonly string[] Kinds = { "suspender", "reiniciar", "apagar", "pantalla" };
    public static string Pending { get { lock (gate) return pending; } }
    public static int Left { get { lock (gate) return pending == "" ? 0 : Math.Max(0, (int)Math.Ceiling((at - DateTime.UtcNow).TotalSeconds)); } }
    public static void Cancel() { lock (gate) pending = ""; }
    public static string Name(string what) { return what == "suspender" ? "suspenderá" : what == "reiniciar" ? "reiniciará" : "apagará"; }

    // Desde una acción automática: más tiempo para cancelar, y no anula una cuenta atrás en marcha.
    public static void Start(string what) { if (Pending == "") Toggle(what, 60, "Es una de tus acciones automáticas."); }

    // Devuelve lo que debe decir el teléfono.
    public static string Toggle(string what) { return Toggle(what, what == "suspender" ? 5 : 30, "Lo has pedido desde el teléfono."); }

    static string Toggle(string what, int seconds, string why)
    {
        if (what == "pantalla") { Fire(what); return "Pantalla apagada. Se enciende al mover el ratón."; }
        lock (gate)
        {
            if (pending != "") { pending = ""; return "Cancelado"; }
            pending = what;
            at = DateTime.UtcNow.AddSeconds(seconds);
        }
        new Thread(delegate()
        {
            while (true)
            {
                Thread.Sleep(200);
                lock (gate)
                {
                    if (pending != what) return;
                    if (DateTime.UtcNow < at) continue;
                    pending = "";
                }
                Fire(what);
                return;
            }
        }) { IsBackground = true }.Start();
        Window.Do(delegate { new PowerForm(what, why).Show(); });
        return "El PC se " + Name(what) + " en " + Left + " segundos. Toca otra vez para cancelar.";
    }

    static void Fire(string what)
    {
#if PRUEBA
        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "energia.log"), what + "\r\n");
#else
        if (what == "pantalla") Window.Do(delegate { SendMessage(Window.Main, 0x112, new IntPtr(0xF170), new IntPtr(2)); });
        else if (what == "suspender") WF.Application.SetSuspendState(WF.PowerState.Suspend, false, false);
        else
            // Con /t 0 Windows no fuerza el cierre: un programa con cambios sin guardar puede detenerlo.
            using (Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), (what == "apagar" ? "/s" : "/r") + " /t 0") { UseShellExecute = false, CreateNoWindow = true })) { }
#endif
    }
}

class PowerForm : CornerForm
{
    public PowerForm(string what, string why) : base("MiDeck: energía")
    {
        var count = new WF.Label { AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 13f), Margin = new WF.Padding(0, 0, 0, 6) };
        Box.Controls.Add(count);
        Box.Controls.Add(Window.Text1(what == "suspender" ? why : why + "\nGuarda tu trabajo o cancélalo.", Window.Soft));
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 12, 0, 0) };
        row.Controls.Add(Window.Btn("Cancelar", true, delegate { Power.Cancel(); Close(); }));
        Box.Controls.Add(row);
        Action draw = delegate { count.Text = "El PC se " + Power.Name(what) + " en " + Power.Left + " s"; };
        draw();
        FormClosing += delegate(object o, WF.FormClosingEventArgs e) { if (e.CloseReason == WF.CloseReason.UserClosing && Power.Pending == what && Power.Left > 0) Power.Cancel(); };
        var t = new WF.Timer { Interval = 200, Enabled = true };
        t.Tick += delegate { if (Power.Pending != what) { Close(); return; } draw(); };
        Disposed += delegate { t.Dispose(); };
    }
}

// Portapapeles del PC. Windows solo lo permite desde un hilo STA.
static class Clip
{
    const int Max = 20000;
#if PRUEBA
    public static WF.IDataObject Fake = new WF.DataObject(); // las pruebas no tocan el portapapeles real
    static WF.IDataObject Read() { return Fake; }
    static void Write(string s) { Fake = new WF.DataObject(WF.DataFormats.UnicodeText, s); }
#else
    static WF.IDataObject Read() { return WF.Clipboard.GetDataObject(); }
    static void Write(string s) { WF.Clipboard.SetDataObject(new WF.DataObject(WF.DataFormats.UnicodeText, s), true, 10, 50); }
#endif

    static void Sta(Action what)
    {
        Exception bad = null;
        var t = new Thread(delegate() { try { what(); } catch (Exception e) { bad = e; } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        if (!t.Join(4000)) throw new DeckException("Otro programa está usando el portapapeles. Prueba otra vez.");
        if (bad is DeckException) throw new DeckException(bad.Message);
        if (bad != null) throw new DeckException("Otro programa está usando el portapapeles. Prueba otra vez.");
    }

    public static void Set(string s)
    {
        s = s.Replace("\0", "").Replace("\r\n", "\n").Replace("\n", "\r\n");
        if (s.Trim() == "") throw new DeckException("Escribe algo antes de enviarlo");
        if (s.Length > Max) throw new DeckException("El texto es demasiado largo");
        Sta(delegate { Write(s); });
    }

    public static string Get()
    {
        string res = "";
        Sta(delegate
        {
            var d = Read();
            if (d == null) return;
            // Así marcan los gestores de contraseñas lo que no debe salir del portapapeles.
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore") || Off(d, "CanIncludeInClipboardHistory"))
                throw new DeckException("Lo copiado en el PC está marcado como privado, como una contraseña. No se envía.");
            res = d.GetData(WF.DataFormats.UnicodeText, true) as string ?? "";
        });
        if (res.Trim() == "") throw new DeckException("No hay ningún texto copiado en el PC");
        if (res.Length > Max) throw new DeckException("El texto copiado en el PC es demasiado largo");
        return res;
    }

    static bool Off(WF.IDataObject d, string name)
    {
        if (!d.GetDataPresent(name)) return false;
        var m = d.GetData(name) as MemoryStream;
        return m != null && m.ReadByte() == 0;
    }
}

// Textos y fotos que manda el teléfono. Las fotos necesitan que el dueño lo permita una vez en el PC.
static class Share
{
    public const int Max = 30 << 20;
    static readonly object gate = new object(), saving = new object();
    static readonly Dictionary<string, DateTime> denied = new Dictionary<string, DateTime>();
    static string asking = "";
    static DateTime askedAt;
    static readonly Guid Downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    // Descargas y no Imágenes, porque OneDrive suele subir Imágenes a Internet.
    public static string Folder()
    {
#if PRUEBA
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fotos");
#else
        IntPtr p;
        string dir = SHGetKnownFolderPath(Downloads, 0, IntPtr.Zero, out p) == 0 ? Marshal.PtrToStringUni(p) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Marshal.FreeCoTaskMem(p);
        return Path.Combine(dir, "MiDeck");
#endif
    }

    public static bool May(string id) { return id == "" || Phones.Photos(id); }

    // Pregunta en el PC. Devuelve false mientras no haya respuesta.
    public static bool Ask(string id)
    {
        if (May(id)) return true;
        lock (gate)
        {
            DateTime until;
            if (denied.TryGetValue(id, out until) && until > DateTime.UtcNow) throw new DeckException("El PC no permitió guardar las fotos. Espera un minuto para volver a pedirlo.");
            bool free = asking == "" || DateTime.UtcNow - askedAt > TimeSpan.FromSeconds(12);
            if (free) { asking = id; Window.Do(delegate { System.Media.SystemSounds.Exclamation.Play(); new PhotoForm(id).Show(); }); }
            if (asking == id) askedAt = DateTime.UtcNow;
        }
        return false;
    }

    public static bool Waiting(string id) { lock (gate) return asking == id && DateTime.UtcNow - askedAt <= TimeSpan.FromSeconds(12); }

    public static void Answer(string id, bool yes)
    {
        lock (gate)
        {
            if (asking == id) asking = "";
            if (!yes) { denied[id] = DateTime.UtcNow.AddMinutes(1); return; }
        }
        Phones.AllowPhotos(id);
    }

    // El tipo sale del contenido, no de lo que diga el teléfono: solo se guardan imágenes.
    static string Kind(byte[] b, int n)
    {
        if (n < 12) return "";
        if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
        string s = Encoding.GetEncoding(28591).GetString(b, 0, 12);
        if (s.StartsWith("\u0089PNG\r\n\u001a\n")) return ".png";
        if (s.StartsWith("GIF87a") || s.StartsWith("GIF89a")) return ".gif";
        if (s.StartsWith("RIFF") && s.EndsWith("WEBP")) return ".webp";
        if (s.Substring(4) == "ftypheic" || s.Substring(4) == "ftypmif1" || s.Substring(4) == "ftypheix") return ".heic";
        return "";
    }

    static void Disk(Action what)
    {
        try { what(); }
        catch (Exception e)
        {
            if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
            Program.Log("No se pudo guardar una foto: " + e.Message);
            throw new DeckException("El PC no pudo guardar la foto. Mira si queda espacio en el disco.");
        }
    }

    // left cuenta lo que falta por leer del teléfono.
    public static void Photo(Stream s, ref int left)
    {
        if (left > Max) throw new DeckException("La foto pesa demasiado. El máximo son 30 MB.");
        var buf = new byte[65536];
        int n = 0, k;
        while (n < 12 && left > 0)
        {
            if ((k = s.Read(buf, n, Math.Min(buf.Length - n, left))) <= 0) throw new IOException("envío cortado");
            n += k; left -= k;
        }
        string ext = Kind(buf, n), dir = Folder(), tmp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tmp");
        if (ext == "") throw new DeckException("Ese archivo no es una foto");
        FileStream f = null;
        try
        {
            Disk(delegate { Directory.CreateDirectory(dir); f = File.Create(tmp); });
            while (true)
            {
                int len = n;
                Disk(delegate { f.Write(buf, 0, len); });
                if (left <= 0) break;
                if ((n = s.Read(buf, 0, Math.Min(buf.Length, left))) <= 0) throw new IOException("envío cortado");
                left -= n;
            }
            Disk(delegate
            {
                f.Dispose();
                lock (saving)
                {
                    string name = Path.Combine(dir, "Foto " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss")), to = name + ext;
                    for (int i = 2; File.Exists(to); i++) to = name + " (" + i + ")" + ext;
                    File.Move(tmp, to);
                }
            });
        }
        finally
        {
            if (f != null) f.Dispose();
            try { File.Delete(tmp); } catch (Exception) { }
        }
        Window.Do(delegate { ShareForm.Photo(); });
    }

    // Solo direcciones web: otro tipo de enlace podría abrir programas.
    public static string Link(string s)
    {
        Uri u;
        s = s.Trim();
        return s.Length < 2000 && s.IndexOfAny(new[] { ' ', '\n', '\r', '\t' }) < 0 && Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") ? u.AbsoluteUri : "";
    }
}

class PhotoForm : CornerForm
{
    bool answered;
    public PhotoForm(string id) : base("MiDeck: fotos")
    {
        Box.Controls.Add(new WF.Label { Text = "¿Guardar las fotos de este teléfono?", AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 13f), Margin = new WF.Padding(0, 0, 0, 6) });
        Box.Controls.Add(new WF.Label { Text = Phones.NameFor(id), UseMnemonic = false, AutoSize = true, Margin = new WF.Padding(0, 0, 0, 10) });
        Box.Controls.Add(Window.Text1("Irán a la carpeta MiDeck, dentro de Descargas.\nSolo se pregunta una vez.", Window.Soft));
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 12, 0, 0) };
        row.Controls.Add(Window.Btn("Permitir", true, delegate { End(id, true); }));
        row.Controls.Add(Window.Btn("No permitir", false, delegate { End(id, false); }));
        Box.Controls.Add(row);
        FormClosing += delegate(object o, WF.FormClosingEventArgs e) { if (!answered && e.CloseReason == WF.CloseReason.UserClosing) Share.Answer(id, false); };
        var t = new WF.Timer { Interval = 1000, Enabled = true };
        t.Tick += delegate { if (!Share.Waiting(id)) { answered = true; Close(); } };
        Disposed += delegate { t.Dispose(); };
    }
    void End(string id, bool yes) { answered = true; Share.Answer(id, yes); Close(); }
}

// Aviso breve de lo que acaba de llegar. Se va solo.
class ShareForm : CornerForm
{
    static ShareForm open;
    static int photos;
    ShareForm(string title, string text, string button, Action go) : base("MiDeck: recibido")
    {
        Box.Controls.Add(new WF.Label { Text = title, AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 13f), Margin = new WF.Padding(0, 0, 0, 6) });
        Box.Controls.Add(new WF.Label { Text = text, UseMnemonic = false, AutoSize = true, MaximumSize = new Dr.Size(380, 0), ForeColor = Window.Soft });
        if (button != null)
        {
            var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 12, 0, 0) };
            row.Controls.Add(Window.Btn(button, true, delegate { try { go(); } catch (Exception e) { Program.Log("No se pudo abrir: " + e.Message); } Close(); }));
            Box.Controls.Add(row);
        }
        var t = new WF.Timer { Interval = 12000, Enabled = true };
        t.Tick += delegate { Close(); };
        Disposed += delegate { t.Dispose(); };
        FormClosed += delegate { if (open == this) { open = null; photos = 0; } };
    }
    static void Put(ShareForm f) { var old = open; open = f; if (old != null) old.Close(); f.Show(); }

    public static void Message(string s)
    {
        photos = 0;
        string link = Share.Link(s), cut = s.Trim();
        if (cut.Length > 160) cut = cut.Substring(0, 160) + "…";
        Put(new ShareForm(link != "" ? "Enlace recibido" : "Texto recibido", cut + "\n\nYa está copiado: pégalo con Ctrl+V.", link != "" ? "Abrir enlace" : null, delegate { using (Process.Start(link)) { } }));
    }
    public static void Photo()
    {
        photos++;
        Put(new ShareForm(photos == 1 ? "Foto recibida" : photos + " fotos recibidas", "Guardado en Descargas, carpeta MiDeck.", "Abrir carpeta", delegate { using (Process.Start("explorer.exe", "\"" + Share.Folder() + "\"")) { } }));
    }
}

// Lista de teléfonos autorizados, para quitarles el acceso.
class PhonesForm : WF.Form
{
    readonly WF.FlowLayoutPanel box;
    public PhonesForm() { Window.Style(this, "Teléfonos autorizados"); MinimizeBox = false; StartPosition = WF.FormStartPosition.CenterParent; box = Window.Box(this); Draw(); }

    void Draw()
    {
        box.SuspendLayout();
        while (box.Controls.Count > 0) box.Controls[0].Dispose();
        var all = Phones.All();
        if (all.Count > 0) box.Controls.Add(Window.Btn("Más opciones", true, delegate { Close(); Program.Open(Window.EditorAt("telefonos")); })); if (box.Controls.Count > 0) box.Controls[0].Margin = new WF.Padding(0, 0, 0, 12);
        box.Controls.Add(Window.Text1(all.Count == 0 ? "Todavía no hay ninguno. Al conectar un teléfono,\nMiDeck te preguntará aquí si lo autorizas." : "Elige para qué se usa cada teléfono. El cambio se aplica al momento.", Window.Soft));
        if (all.Count > 0)
        {
            var grid = new WF.TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = new WF.Padding(0, 12, 0, 0) };
            foreach (var p in all)
            {
                var one = p;
                DateTime d;
                string seen = DateTime.TryParse(p.Seen, out d) ? d.ToString("dd/MM/yyyy") : "";
                grid.Controls.Add(new WF.Label { Text = p.Name + "\nÚltimo uso: " + seen, UseMnemonic = false, AutoSize = true, Margin = new WF.Padding(0, 4, 24, 8) });
                var c = new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 190, Margin = new WF.Padding(0, 8, 16, 8), AccessibleName = "Función de " + p.Name };
                var ids = new List<string> { "" }; c.Items.Add("Todo MiDeck");
                foreach (var r in Role.All) { ids.Add(r.Id); c.Items.Add(r.Name); }
                if (p.Role == "" && p.Only != null) { ids.Add("paginas"); c.Items.Add("Páginas elegidas"); }
                c.SelectedIndex = p.Role != "" ? ids.IndexOf(p.Role) : p.Only == null ? 0 : ids.Count - 1;
                c.MouseWheel += delegate(object o, WF.MouseEventArgs e) { ((WF.HandledMouseEventArgs)e).Handled = true; }; // la rueda no cambia la función sin querer
                c.SelectionChangeCommitted += delegate
                {
                    string want = ids[c.SelectedIndex]; if (want == "paginas") return;
                    try { Phones.Change(new Dictionary<string, object> { { "id", one.Id }, { "funcion", want } }); } catch (DeckException) { }
                    BeginInvoke((Action)Draw);
                };
                grid.Controls.Add(c);
                var b = Window.Btn("Quitar acceso", false, delegate { Phones.Forget(one.Id); BeginInvoke((Action)Draw); });
                b.AccessibleName = "Quitar acceso a " + p.Name;
                grid.Controls.Add(b);
            }
            box.Controls.Add(grid);
        }
        box.ResumeLayout();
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
    public const string Version = "9.0.0";
#if PRUEBA
    const string Feed = "http://127.0.0.1:8797/latest", Files = "http://127.0.0.1:8797/";
#else
    const string Feed = "https://api.github.com/repos/simonrovi-web/MiDeck/releases/latest", Files = "https://github.com/simonrovi-web/MiDeck/releases/download/";
#endif
    public const string Page = "https://github.com/simonrovi-web/MiDeck/releases/latest";
    static string url, sum;
    public static string Found = "";

    public static WebClient Client()
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        var c = new WebClient { Encoding = Encoding.UTF8 };
        c.Headers["User-Agent"] = "MiDeck";
        return c;
    }

    // Lo que se pide desde los ajustes del teléfono. El teléfono solo puede abrir en el PC el instalador publicado:
    // la instalación se confirma siempre en el PC.
    static readonly object gate = new object();
    static bool busy;
    static string state = "";
    static DateTime looked, opened;

    public static Dictionary<string, object> State()
    {
        lock (gate) return new Dictionary<string, object> { { "version", Version }, { "nueva", Found }, { "estado", state }, { "ocupado", busy } };
    }

    public static void Remote(bool install)
    {
        lock (gate)
        {
            var now = DateTime.UtcNow;
            if (busy) return;
            if (install && Found == "") throw new DeckException("No hay ninguna versión nueva");
            if (now - (install ? opened : looked) < TimeSpan.FromSeconds(15)) return;
            if (install) opened = now; else looked = now;
            busy = true; state = install ? "Descargando en el PC…" : "Buscando…";
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string res;
            try
            {
                if (install) { bool file = url != null; Install(); res = file ? "El instalador está abierto en el PC. Termina allí la instalación." : "Se ha abierto la página de descarga en el PC."; }
                else res = Check() ? "" : "Tienes la última versión.";
            }
            catch (DeckException e) { res = e.Message; }
            catch (Exception) { res = install ? "No se pudo descargar. Comprueba la conexión del PC." : "No se pudo consultar. Comprueba la conexión del PC."; }
            lock (gate) { busy = false; state = res; }
        });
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
// Equipo de cámaras: cada teléfono conectado es un puesto, con su cámara, los avisos que recibe y lo que responde.
// Voz comprimida a la cuarta parte (ADPCM de 4 bits). Cada trozo se entiende solo, así que perder uno no estropea los siguientes.
// Lleva la primera muestra (2 bytes), el tamaño del paso (1), un hueco (1) y dos muestras por byte.
static class Adpcm
{
    static readonly int[] Move = { -1, -1, -1, -1, 2, 4, 6, 8 };
    static readonly int[] Steps = Make();
    static int[] Make() { var s = new int[89]; double v = 7; for (int i = 0; i < 89; i++) { s[i] = Math.Min(32767, (int)Math.Round(v)); v *= 1.1; } return s; }
    static int Next(int code, ref int last, ref int k)
    {
        int step = Steps[k], d = step >> 3;
        if ((code & 4) != 0) d += step; if ((code & 2) != 0) d += step >> 1; if ((code & 1) != 0) d += step >> 2;
        last = Math.Max(-32768, Math.Min(32767, (code & 8) != 0 ? last - d : last + d));
        k = Math.Max(0, Math.Min(88, k + Move[code & 7]));
        return last;
    }
    public static byte[] Encode(byte[] pcm)
    {
        int n = pcm.Length / 2, last = BitConverter.ToInt16(pcm, 0), k = 0, sum = 0, m = Math.Min(n, 24);
        for (int i = 1; i < m; i++) sum += Math.Abs(BitConverter.ToInt16(pcm, i * 2) - BitConverter.ToInt16(pcm, i * 2 - 2));
        while (k < 88 && Steps[k] * m < sum) k++; // empieza ya con el paso que pide el sonido
        var d = new byte[4 + (n + 1) / 2]; d[0] = pcm[0]; d[1] = pcm[1]; d[2] = (byte)k;
        for (int i = 0; i < n; i++)
        {
            int e = BitConverter.ToInt16(pcm, i * 2) - last, code = 0, step = Steps[k]; if (e < 0) { code = 8; e = -e; }
            if (e >= step) { code |= 4; e -= step; } if (e >= step >> 1) { code |= 2; e -= step >> 1; } if (e >= step >> 2) code |= 1;
            Next(code, ref last, ref k); d[4 + i / 2] |= (byte)(i % 2 == 0 ? code : code << 4);
        }
        return d;
    }
    public static byte[] Decode(byte[] d)
    {
        int last = BitConverter.ToInt16(d, 0), k = Math.Min(88, (int)d[2]); var pcm = new byte[(d.Length - 4) * 4];
        for (int i = 0; i < pcm.Length / 2; i++) { int v = Next(d[4 + i / 2] >> (i % 2 * 4) & 15, ref last, ref k); pcm[i * 2] = (byte)v; pcm[i * 2 + 1] = (byte)(v >> 8); }
        return pcm;
    }
}

static class Crew
{
    public class Line { public readonly List<byte[]> Sound = new List<byte[]>(); internal Post At; internal int Id; internal volatile int To; internal string Key; internal bool Boss { get { return At == null; } } internal long Loud; internal volatile bool Small; }
    internal class Post { public int Id, Lines, Number; public string Key, Cam = "", Person = "", Reply = "", Text = ""; public int Mic, Calls, Shuts; public bool Ear, Open, Seen = true; public DateTime Left, Ends; }
    static readonly object gate = new object();
    static readonly List<Post> posts = new List<Post>(); static readonly List<Line> lines = new List<Line>();
    static int last, lastLine;

    // El valor del botón: el micrófono en la primera línea y, si se han cambiado, una frase en cada una de las demás.
    static readonly string[] Usual = { "Prepárate", "Vas a salir al aire", "Plano abierto", "Primer plano", "Más a la izquierda", "Más a la derecha", "Enfoca", "No te muevas", "Sigue así", "Descansa" };
    public static void Check(string v)
    {
        var p = v.Split('\n');
        if (p[0] != "") Endpoints.Check(p[0]);
        if (p.Length > 21) throw new DeckException("el intercom admite 20 frases como mucho");
        for (int i = 1; i < p.Length; i++) if (p[i].Trim() == "" || p[i].Length > 80) throw new DeckException("cada frase del intercom puede tener 80 letras como mucho");
    }
    static string Named(string v) { v = v.Replace("\r", " ").Replace("\n", " ").Trim(); return v.Length > 30 ? v.Substring(0, 30) : v; }

    // Cuenta atrás: 0 la para. Se manda lo que falta, así todos los teléfonos cambian a la vez aunque su hora sea distinta.
    public static void Count(int to, int secs)
    {
        lock (gate)
        {
            var who = posts.FindAll(p => Here(p) && In(p, to));
            if (who.Count == 0 && secs > 0) throw new DeckException(to <= 0 ? "No hay ningún puesto de cámara abierto" : "Ese puesto ya no está conectado");
            foreach (var p in who) p.Ends = secs == 0 ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(secs);
        }
    }
    // A quién va algo: 0 todo el equipo, -2 quienes llevan cámara, -3 el resto, -4 solo quien dirige; si no, el número de un puesto.
    static bool In(Post p, int to) { return to == 0 || p.Id == to || to == -2 && p.Cam != "" && p.Cam != "equipo" || to == -3 && (p.Cam == "" || p.Cam == "equipo"); }
    // Timbre: el teléfono suena, vibra y lo dice en grande.
    public static void Call(int to) { Each(to, p => { p.Calls++; if (p.Reply != "ayuda") p.Reply = ""; }); }
    // Cierra los micrófonos que se han quedado abiertos.
    public static void Shut(int to) { Each(to, p => { p.Shuts++; p.Open = false; }); }
    static void Each(int to, Action<Post> act)
    {
        lock (gate)
        {
            var who = posts.FindAll(p => Here(p) && In(p, to));
            if (who.Count == 0) throw new DeckException(to <= 0 ? "No hay ningún puesto de cámara abierto" : "Ese puesto ya no está conectado");
            who.ForEach(act);
        }
    }
    static int Remaining(Post p) { double s = (p.Ends - DateTime.UtcNow).TotalSeconds; return s > 0 ? (int)Math.Ceiling(s) : s > -1.5 ? 0 : -1; }

    static string Short(string v) { return v.Length > 200 ? v.Substring(0, 200) : v; }

    public static Line Join(string key, string cam, string person)
    {
        lock (gate)
        {
            var p = posts.Find(x => x.Key == key);
            if (p == null) posts.Add(p = new Post { Id = ++last, Key = key });
            if (cam != "") p.Cam = Short(cam);
            p.Person = Named(person);
            p.Lines++; p.Mic = 0; p.Ear = p.Open = false;
            var l = new Line { At = p, Id = NextLine(), Key = key }; lines.Add(l);
            return l;
        }
    }
    public static void Leave(Line l) { lock (gate) { lines.Remove(l); if (l.At == null) return; l.At.Lines--; l.At.Left = DateTime.UtcNow; } }

    public static void Heard(Line l, char what, string v)
    {
        int n;
        if (l.At == null) { if (what == 't' && int.TryParse(v, out n) && n >= -3 && n != -1) l.To = n; return; }
        if (what == 't') { l.To = v == "-4" ? -4 : 0; return; }
        lock (gate)
        {
            if (what == 'c') l.At.Cam = Short(v);
            else if (what == 'm') l.At.Person = Named(v);
            else if (what == 'r' && Array.IndexOf(new[] { "", "listo", "espera", "ayuda" }, v) >= 0) l.At.Reply = v;
            // Micrófono (0 no, 1 abierto, 2 probado) y si tiene sonido.
            else if (what == 's' && (v.Length == 2 || v.Length == 3) && v[0] >= '0' && v[0] <= '2') { l.At.Mic = v[0] - '0'; l.At.Ear = v[1] == '1'; l.At.Open = v.Length == 3 && v[2] == '1'; }
            else if (what == 'v' && int.TryParse(v, out n) && n == l.At.Number) l.At.Seen = true;
        }
    }

    // Todos los puestos miran lo mismo: se calcula una vez y sirve durante un momento. Cada uno recibe su copia.
    static readonly object lampGate = new object(); static Dictionary<string, object> lamps; static string lampText; static DateTime lampAt;
    static Dictionary<string, object> Lights() { string text; return new Dictionary<string, object>(Lights(out text)); }
    // Sin copiar, para solo leer, y ya convertido a texto.
    static Dictionary<string, object> Lights(out string text)
    {
        lock (lampGate)
        {
            var now = DateTime.UtcNow;
            if (lamps == null || now < lampAt || (now - lampAt).TotalMilliseconds > 50) { Stage.Lamp(); var d = Atem.Lights(); Program.Obs.Lights(d); string t = Json.Write(d); if (t != lampText) lampText = t; lamps = d; lampAt = now; }
            text = lampText; return lamps;
        }
    }
    static Dictionary<string, object> Find(Dictionary<string, object> lights, string cam)
    {
        foreach (string k in new[] { "fuentes", "escenas" }) foreach (var o in (List<object>)lights[k]) if (Json.Str((Dictionary<string, object>)o, "id") == cam) return (Dictionary<string, object>)o;
        return null;
    }

    // Lo que ve quien lleva la cámara.
    public static string State(Line l)
    {
        string all; var seen = Lights(out all); var d = new Dictionary<string, object>(); int to = Voice.To; bool talk = Voice.On;
        lock (gate)
        {
            var p = l.At; var mine = Find(seen, p.Cam);
            d["camara"] = p.Cam; d["luz"] = Json.Str(mine, "luz"); d["nombre"] = Json.Str(mine, "nombre");
            d["mensaje"] = p.Seen ? "" : p.Text; d["n"] = p.Number; d["respuesta"] = p.Reply; d["habla"] = talk && Hears(l, to); d["jefes"] = Bosses(l); d["llama"] = p.Calls; d["calla"] = p.Shuts; d["voz"] = Voices(seen, l); d["cuenta"] = Remaining(p); d["escaleta"] = Rundown.Team(); d["planos"] = Shots.For(p.Cam, Json.Str(mine, "nombre")); d["correo"] = TeamChat.Last(p.Key); d["graba"] = Tape.Now;
        }
        return all.Substring(0, all.Length - 1) + "," + Json.Write(d).Substring(1);
    }

    static bool Here(Post p) { return p.Lines > 0; }
    // Alguien pide ayuda: enciende el botón del intercom.
    public static bool Calling { get { lock (gate) return posts.Exists(p => Here(p) && p.Reply == "ayuda"); } }

    // Lo que ve quien dirige. Un puesto que se corta sigue un minuto en la lista, para que se note.
    public static Dictionary<string, object> Board(string setup)
    {
        var d = Lights(); var list = new List<object>(); int left = -1;
        var own = new List<string>(setup.Split('\n')); own.RemoveAt(0);
        lock (gate)
        {
            posts.RemoveAll(p => !Here(p) && (DateTime.UtcNow - p.Left).TotalMinutes > 60);
            foreach (var p in posts)
            {
                if (!Here(p) && (DateTime.UtcNow - p.Left).TotalSeconds > 60) continue;
                var mine = Find(d, p.Cam); string name = Json.Str(mine, "nombre");
                if (name == "") name = p.Cam.StartsWith("obs:") ? p.Cam.Substring(4) : p.Cam == "" ? "Sin cámara elegida" : p.Cam == "equipo" ? "Equipo" : "Entrada " + p.Cam;
                if (p.Person != "") name = p.Person + ", " + (p.Cam == "" ? "sin cámara elegida" : name);
                if (Here(p)) left = Math.Max(left, Remaining(p));
                list.Add(new Dictionary<string, object> { { "id", p.Id }, { "nombre", name }, { "telefono", Phones.NameFor(p.Key) }, { "luz", Json.Str(mine, "luz") }, { "aqui", Here(p) }, { "habla", lines.Exists(l => l.At == p && Talking(l)) }, { "respuesta", p.Reply }, { "camara", p.Cam != "" && p.Cam != "equipo" }, { "micro", p.Mic }, { "abierto", p.Open }, { "oye", p.Ear }, { "mensaje", p.Text }, { "visto", p.Seen } });
            }
        }
        return new Dictionary<string, object> { { "puestos", list }, { "habla", Voice.On }, { "a", Voice.To }, { "nivel", Voice.Level }, { "fallo", Voice.Failed }, { "aire", Program.Obs.HotMic }, { "cuenta", left }, { "frases", own.Count > 0 ? own.ToArray() : Usual } };
    }

    // 0 es todo el equipo. Un mensaje vacío quita el que haya.
    public static void Tell(int to, string text)
    {
        text = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        if (text.Length > 80) throw new DeckException("El mensaje puede tener 80 letras como mucho");
        lock (gate)
        {
            var who = posts.FindAll(p => Here(p) && In(p, to));
            if (who.Count == 0) throw new DeckException(to <= 0 ? "No hay ningún puesto de cámara abierto" : "Ese puesto ya no está conectado");
            foreach (var p in who) { p.Text = text; p.Seen = text == ""; p.Number++; if (p.Reply != "ayuda") p.Reply = ""; }
        }
    }
    public static void Attend(int id) { lock (gate) foreach (var p in posts) if (p.Id == id && p.Reply == "ayuda") p.Reply = ""; }

    // Voz del equipo: lo que dice un teléfono llega a todos los demás. Cada trozo lleva delante el número de quien habla (0 es el micrófono del PC)
    // para que el teléfono pueda juntar varias voces. Si uno va atrasado, pierde lo más viejo en vez de acumular retraso.
    // Se comprime una vez para todos; sin comprimir solo va a quien no haya pedido la voz comprimida.
    public static void Say(byte[] b, byte[] small, int to, Line from, string skip)
    {
        int id = from == null ? 0 : from.Id; byte[] full = null, tight = null; if (to != -1) Tape.Feed(id, b);
        List<Line> who;
        lock (gate) who = lines.FindAll(l => l != from && Hears(l, to) && (l.At != null || l.Key != skip));
        foreach (var l in who) if (l.Small) { if (tight == null) tight = Tag(id, small ?? Adpcm.Encode(b)); } else if (full == null) full = Tag(id, b);
        foreach (var l in who) lock (l)
        {
            var d = l.Small ? tight : full;
            var mine = l.Sound.FindAll(x => x[0] == d[0] && x[1] == d[1]);
            if (mine.Count >= 8) l.Sound.Remove(mine[0]);
            l.Sound.Add(d); Monitor.PulseAll(l);
        }
    }
    static byte[] Tag(int id, byte[] b) { var d = new byte[b.Length + 2]; d[0] = (byte)id; d[1] = (byte)(id >> 8); b.CopyTo(d, 2); return d; }
    // 0 es todo el equipo; con un puesto elegido, lo oyen ese puesto y quien dirige. La prueba del editor (-1) no la oye nadie.
    static bool Hears(Line l, int to) { return to == 0 || to != -1 && (l.At == null || In(l.At, to)); }
    // Voces de dirección que se oyen ahora en este teléfono: mientras hablan, las demás bajan.
    static List<object> Bosses(Line me)
    {
        var all = new List<object>(); if (Voice.On && Hears(me, Voice.To) && (me.At != null || me.Key != Voice.Owner)) all.Add(0);
        foreach (var l in lines) if (l != me && l.Boss && Talking(l) && Hears(me, l.To)) all.Add(l.Id);
        return all;
    }
    public static void Talk(Line l, byte[] b)
    {
        byte[] small = null;
        if (l.Small) { if (b.Length < 5) return; small = b; b = Adpcm.Decode(b); }
        if (b.Length < 2 || b.Length % 2 != 0) return;
        for (int i = 0; i < b.Length; i += 2) if (Math.Abs((int)BitConverter.ToInt16(b, i)) > 300) { l.Loud = DateTime.UtcNow.Ticks; break; }
        Say(b, small, l.To, l, "");
    }
    static bool Talking(Line l) { return DateTime.UtcNow.Ticks - Interlocked.Read(ref l.Loud) < TimeSpan.TicksPerMillisecond * 600; }
    static string Title(Dictionary<string, object> lights, Post p)
    {
        string name = Json.Str(Find(lights, p.Cam), "nombre");
        return p.Person != "" ? p.Person : name != "" ? name : p.Cam == "equipo" ? "Equipo" : "Un puesto";
    }
    // Nombres de quienes hablan y se oyen en este teléfono.
    static string Voices(Dictionary<string, object> lights, Line me)
    {
        var all = new List<string>();
        if (Voice.On && Hears(me, Voice.To) && (me.At != null || me.Key != Voice.Owner)) all.Add("Dirección");
        foreach (var l in lines) if (l != me && Talking(l) && Hears(me, l.To)) { string n = l.At == null ? "Dirección" : Title(lights, l.At); if (!all.Contains(n)) all.Add(n); }
        return string.Join(", ", all.ToArray());
    }
    // Quien dirige también oye y puede hablar desde su teléfono, sin ocupar un puesto.
    public static Line Direct(string key) { lock (gate) { var l = new Line { Id = NextLine(), Key = key }; lines.Add(l); return l; } }
    static int NextLine() { do lastLine = lastLine % 32000 + 1; while (lines.Exists(l => l.Id == lastLine)); return lastLine; }
    public static string Listen(Line l, string who) { string all; var d = Lights(out all); lock (gate) return Json.Write(new Dictionary<string, object> { { "voz", Voices(d, l) }, { "jefes", Bosses(l) }, { "correo", TeamChat.Last(who) }, { "graba", Tape.Now } }); }

    // Para los mensajes escritos: quién está, sin decir la clave de su teléfono.
    public static List<KeyValuePair<string, string>> People(string but)
    {
        string all; var seen = Lights(out all);
        lock (gate) return posts.FindAll(p => Here(p) && p.Key != but).ConvertAll(p => new KeyValuePair<string, string>(p.Id.ToString(), Title(seen, p) == "Un puesto" ? "Puesto " + p.Id : Title(seen, p)));
    }
    public static string KeyOf(string id) { lock (gate) { var p = posts.Find(x => x.Id.ToString() == id); return p == null ? "?" : p.Key; } }
    public static string Called(string who)
    {
        string all, s; var seen = Lights(out all); lock (gate) { var p = posts.Find(x => x.Key == who); s = p == null ? "" : Title(seen, p); }
        if (s == "" || s == "Un puesto") s = Phones.NameFor(who); return s == "" ? "PC" : s;
    }
}

// Conexión cifrada, en el mismo puerto que la normal. Los navegadores solo dejan usar el micrófono del teléfono con ella.
// El certificado lo crea cada PC la primera vez y se queda en su carpeta. Nadie lo avala: el navegador avisa y hay que aceptarlo.
static class Safe
{
    static readonly object gate = new object();
    static X509Certificate2 cert; static bool tried;
    public static X509Certificate2 Cert
    {
        get
        {
            lock (gate)
            {
                if (!tried) { tried = true; try { cert = Load(); } catch (Exception e) { Program.Log("Sin conexión cifrada: " + e.Message); } }
                return cert;
            }
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)] // con un .NET antiguo falla al entrar, no al arrancar MiDeck
    static X509Certificate2 Load()
    {
        string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "seguro.pfx");
        try { if (File.Exists(file)) { var old = new X509Certificate2(File.ReadAllBytes(file), "", X509KeyStorageFlags.UserKeySet); if (old.HasPrivateKey && old.NotAfter > DateTime.Now.AddDays(30)) return old; } } catch (CryptographicException) { }
        using (var key = new RSACng(2048))
        {
            var q = new CertificateRequest("CN=MiDeck", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            q.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            q.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            q.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
            var names = new SubjectAlternativeNameBuilder(); names.AddDnsName("mideck.local"); q.CertificateExtensions.Add(names.Build());
            byte[] pfx; using (var made = q.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(800))) pfx = made.Export(X509ContentType.Pfx, "");
            File.WriteAllBytes(file, pfx);
            return new X509Certificate2(pfx, "", X509KeyStorageFlags.UserKeySet);
        }
    }
}

// Voz de quien dirige: del micrófono del PC a los puestos de cámara. El micrófono solo se abre mientras el teléfono
// lo pide varias veces por segundo; si deja de hacerlo, se cierra solo. No se guarda nada.
static class Voice
{
    const int Rate = 24000, Block = 960; // 40 milisegundos
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Format { public short Tag, Channels; public int Rate, Bytes; public short Align, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Caps { public short Maker, Product; public int Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public int Formats; public short Channels, Reserved; }
    [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int waveInGetDevCapsW(UIntPtr id, out Caps c, int size);
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int id, ref Format f, IntPtr call, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

    static readonly object gate = new object();
    static readonly Dictionary<string, long> stamps = new Dictionary<string, long>();
    static DateTime until; static bool running; static string device = "", owner = "";
    static volatile bool on; static volatile int to, level; static volatile string failed = "";
    public static bool On { get { return on; } }
    public static int To { get { return to; } }
    public static string Owner { get { return owner; } }
    public static int Level { get { return on ? level : 0; } }
    public static string Failed { get { return failed; } }

    // "stamp" es la hora del teléfono: una petición que llega tarde no vuelve a abrir el micrófono.
    public static void Hold(string who, long stamp, bool talk, int target, string mic)
    {
        lock (gate)
        {
            long old; if (stamps.TryGetValue(who, out old) && stamp <= old) return;
            if (stamps.Count > 100) stamps.Clear();
            stamps[who] = stamp;
            if (!talk) { if (owner == who && until > DateTime.UtcNow.AddMilliseconds(150)) until = DateTime.UtcNow.AddMilliseconds(150); return; }
            if (running && owner != who && until > DateTime.UtcNow) throw new DeckException("Ya está hablando otro teléfono");
            owner = who; to = target; device = mic; until = DateTime.UtcNow.AddMilliseconds(1800);
            if (running) return;
            running = true; failed = "";
        }
        new Thread(Run) { IsBackground = true }.Start();
    }

    static bool More() { lock (gate) { if (until > DateTime.UtcNow) return true; running = false; on = false; level = 0; return false; } }

    static void Run()
    {
        try { Capture(); }
        catch (Exception e)
        {
            failed = e is DeckException ? e.Message : "No se pudo usar el micrófono del PC";
            Program.Log("Intercom: " + e.Message);
            lock (gate) { until = DateTime.MinValue; running = false; on = false; level = 0; }
        }
    }

    static void Send(byte[] b)
    {
        int top = 0;
        for (int i = 0; i + 1 < b.Length; i += 2) top = Math.Max(top, Math.Abs((int)BitConverter.ToInt16(b, i)));
        level = top * 100 / 32768; on = true;
        Crew.Say(b, null, to, null, owner);
    }

    static int Find(string id)
    {
        if (id == "") return -1; // el predeterminado de Windows
        string name = "";
        foreach (Dictionary<string, object> d in Endpoints.List(true)) if (Json.Str(d, "id") == id) name = Json.Str(d, "nombre");
        if (name != "") for (int i = 0; i < waveInGetNumDevs(); i++) { Caps c; if (waveInGetDevCapsW((UIntPtr)i, out c, Marshal.SizeOf(typeof(Caps))) == 0 && c.Name != "" && name.StartsWith(c.Name)) return i; }
        throw new DeckException("El micrófono elegido para el intercom no está conectado");
    }

    static void Capture()
    {
#if PRUEBA
        // Las pruebas no abren el micrófono: envían un tono.
        for (int n = 0; More(); n += Block)
        {
            var t = new byte[Block * 2];
            for (int i = 0; i < Block; i++) BitConverter.GetBytes((short)(8000 * Math.Sin((n + i) * 2 * Math.PI * 440 / Rate))).CopyTo(t, i * 2);
            Send(t); Thread.Sleep(40);
        }
#else
        string mic; lock (gate) mic = device;
        var f = new Format { Tag = 1, Channels = 1, Rate = Rate, Bytes = Rate * 2, Align = 2, Bits = 16 };
        int size = Marshal.SizeOf(typeof(Header)); IntPtr h;
        using (var ready = new AutoResetEvent(false))
        {
            int bad = waveInOpen(out h, Find(mic), ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000); // avisa con un evento
            if (bad != 0) throw new DeckException(bad == 2 || bad == 6 ? "El PC no tiene ningún micrófono conectado" : "Windows no deja usar el micrófono. Mira su permiso en Configuración, Privacidad, Micrófono");
            var heads = new IntPtr[4];
            try
            {
                for (int i = 0; i < heads.Length; i++)
                {
                    heads[i] = Marshal.AllocHGlobal(size + Block * 2);
                    Marshal.StructureToPtr(new Header { Data = (IntPtr)(heads[i].ToInt64() + size), Length = Block * 2 }, heads[i], false);
                    if (waveInPrepareHeader(h, heads[i], size) != 0 || waveInAddBuffer(h, heads[i], size) != 0) throw new DeckException("No se pudo usar el micrófono del PC");
                }
                if (waveInStart(h) != 0) throw new DeckException("No se pudo usar el micrófono del PC");
                var heard = DateTime.UtcNow;
                for (int k = 0; More();)
                {
                    var one = (Header)Marshal.PtrToStructure(heads[k], typeof(Header));
                    if ((one.Flags & 1) == 0)
                    {
                        if ((DateTime.UtcNow - heard).TotalSeconds > 3) throw new DeckException("El micrófono del PC no manda sonido");
                        ready.WaitOne(200); continue;
                    }
                    var b = new byte[one.Recorded]; Marshal.Copy(one.Data, b, 0, b.Length);
                    if (waveInAddBuffer(h, heads[k], size) != 0) throw new DeckException("El micrófono del PC se ha desconectado");
                    heard = DateTime.UtcNow; k = (k + 1) % heads.Length;
                    if (b.Length > 0) Send(b);
                }
            }
            finally
            {
                waveInReset(h);
                foreach (var p in heads) if (p != IntPtr.Zero) waveInUnprepareHeader(h, p, size);
                waveInClose(h);
                foreach (var p in heads) if (p != IntPtr.Zero) Marshal.FreeHGlobal(p);
            }
        }
#endif
    }
}

// Pantalla del presentador: un teléfono delante de quien habla, con la hora, el directo, los temporizadores y los mensajes del equipo.
static class Stage
{
    static readonly object gate = new object();
    static string text = ""; static bool seen; static int number;
    static long looked, lamp;

    static string Clean(string v) { return (v ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); }
    public static void Check(string v) { if (Clean(v).Length > 80) throw new DeckException("el mensaje puede tener 80 letras como mucho"); }

    static bool Recent(ref long when) { return DateTime.UtcNow.Ticks - Interlocked.Read(ref when) < 4 * TimeSpan.TicksPerSecond; }
    public static void Lamp() { Interlocked.Exchange(ref lamp, DateTime.UtcNow.Ticks); }
    public static bool Lamps { get { return Recent(ref lamp); } }

    // Un mensaje vacío quita el que haya.
    public static string Send(string v)
    {
        v = Clean(v);
        lock (gate) { text = v; seen = false; number++; }
        return v == "" ? "Mensaje quitado" : Recent(ref looked) ? "Mensaje enviado" : "Enviado, pero no hay ninguna pantalla del presentador abierta";
    }
    public static string Toggle(string v) { return Send(On(v) ? "" : v); }

    // Encendido hasta que quien presenta lo toca. El botón de escribir se enciende con cualquier mensaje.
    public static bool On(string v) { v = Clean(v); lock (gate) return text != "" && !seen && (v == "" || v == text); }
    public static void Seen(int n) { lock (gate) if (n == number) seen = true; }
    public static Dictionary<string, object> Sent() { lock (gate) return new Dictionary<string, object> { { "texto", text }, { "visto", seen }, { "pantalla", Recent(ref looked) } }; }

    public static Dictionary<string, object> Screen()
    {
        Interlocked.Exchange(ref looked, DateTime.UtcNow.Ticks);
        var res = new Dictionary<string, object> { { "hora", DateTime.Now.ToString("HH:mm") }, { "directo", Program.Obs.LiveFor }, { "grabando", Program.Obs.RecordedFor }, { "tiempos", Timers.All() }, { "escaleta", Rundown.Team() } };
        lock (gate) { res["mensaje"] = seen ? "" : text; res["n"] = number; }
        return res;
    }
}

static class Timers
{
    // Los que están en marcha, primero el que acaba antes.
    public static List<object> All()
    {
        var list = new List<KeyValuePair<string, Item>>();
        lock (items) list.AddRange(items);
        list.Sort((a, b) => a.Value.End.CompareTo(b.Value.End));
        return list.ConvertAll(p => (object)new Dictionary<string, object> { { "nombre", p.Key.Split('\n')[0] }, { "queda", Math.Max(0, (int)Math.Ceiling((p.Value.End - DateTime.UtcNow).TotalSeconds)) } });
    }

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
        Style(this, "MiDeck");
        StartPosition = WF.FormStartPosition.CenterScreen;
        var box = Box(this);
        var soft = Soft;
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

        if (Phones.All().Count == 0) { var start = Btn("Primera vez: abrir el asistente", true, delegate { Program.Open(EditorAt("asistente")); }); start.Margin = new WF.Padding(0, 0, 0, 14); box.Controls.Add(start); }
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 0, 0, 14) };
        row.Controls.Add(Btn("Cambiar los botones", true, delegate { Program.Open(editor); }));
        row.Controls.Add(Btn("Conectar OBS", false, delegate { ObsForm.Go(); }));
        row.Controls.Add(Btn("Conectar ATEM", false, delegate { AtemForm.Go(); }));
        row.Controls.Add(Btn("Copiar dirección", false, delegate { try { WF.Clipboard.SetText(getAddress().Split('\n')[0]); } catch (ExternalException) { } }));
        row.Controls.Add(Btn("Teléfonos", false, delegate { ShowPhones(); }));
        row.Controls.Add(Btn("Diagnóstico", false, delegate { Program.Open(EditorAt("diagnostico")); }));
        box.Controls.Add(row);

        auto.Text = "Iniciar con Windows"; auto.AutoSize = true; auto.Margin = new WF.Padding(0, 0, 0, 10);
        auto.Click += delegate { SetAuto(auto.Checked); };
        box.Controls.Add(auto);
        box.Controls.Add(Text1("Si cierras esta ventana, MiDeck sigue funcionando.\nPara salir, usa su icono junto al reloj.", soft));

        var menu = new WF.ContextMenuStrip();
        menu.Items.Add("Mostrar MiDeck", null, delegate { Reveal(); });
        menu.Items.Add("Cambiar los botones", null, delegate { Program.Open(editor); });
        menu.Items.Add("Asistente de bienvenida", null, delegate { Program.Open(EditorAt("asistente")); });
        menu.Items.Add("Conectar OBS", null, delegate { ObsForm.Go(); });
        menu.Items.Add("Conectar ATEM", null, delegate { AtemForm.Go(); });
        autoItem.Click += delegate { SetAuto(!autoItem.Checked); };
        menu.Items.Add(autoItem);
        menu.Items.Add("Teléfonos autorizados", null, delegate { ShowPhones(); });
        menu.Items.Add("Buscar versión nueva", null, delegate { LookNew(); });
        menu.Items.Add("Diagnóstico", null, delegate { Program.Open(EditorAt("diagnostico")); });
        menu.Items.Add("Copiar informe de errores", null, delegate { CopyReport(); });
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

    public static readonly Dr.Color Soft = Dr.Color.FromArgb(169, 174, 184);

    // Aspecto común de las ventanas de MiDeck.
    public static void Style(WF.Form f, string title)
    {
        f.Text = title;
        f.Icon = Dr.Icon.ExtractAssociatedIcon(WF.Application.ExecutablePath);
        f.Font = new Dr.Font("Segoe UI", 10f);
        f.AutoScaleMode = WF.AutoScaleMode.Font;
        f.BackColor = Dr.Color.FromArgb(22, 24, 29);
        f.ForeColor = Dr.Color.FromArgb(242, 243, 245);
        f.FormBorderStyle = WF.FormBorderStyle.FixedSingle;
        f.MaximizeBox = false;
        f.AutoSize = true;
        f.AutoSizeMode = WF.AutoSizeMode.GrowAndShrink;
    }

    public static WF.FlowLayoutPanel Box(WF.Form f)
    {
        var box = new WF.FlowLayoutPanel { FlowDirection = WF.FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new WF.Padding(24, 20, 24, 20) };
        f.Controls.Add(box);
        return box;
    }

    public static void Ask(string id, string name, string ip, string code, string role)
    {
        var w = current;
        if (w == null) return;
        try { w.BeginInvoke((Action)delegate { System.Media.SystemSounds.Exclamation.Play(); new AskForm(id, name, ip, code, role).Show(); }); }
        catch (InvalidOperationException) { }
    }

    public static void Do(Action what)
    {
        var w = current;
        if (w == null) return;
        try { w.BeginInvoke(what); } catch (InvalidOperationException) { }
    }

    void CopyReport()
    {
        try { WF.Clipboard.SetText(Diary.Report()); Notify("Informe copiado", "Pégalo con Ctrl+V donde lo necesites. No lleva el PIN ni la contraseña de OBS. Léelo antes de enviarlo."); }
        catch (ExternalException) { Notify("MiDeck", "No se pudo copiar el informe. Inténtalo otra vez."); }
    }

    public static string Address { get { var w = current; return w == null ? "" : w.getAddress().Split('\n')[0]; } }
    public static string EditorAt(string part) { return Program.EditorPage + "#" + part; }
    void ShowPhones() { Reveal(); using (var f = new PhonesForm()) f.ShowDialog(this); }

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

    public static WF.Label Text1(string t, Dr.Color c) { return new WF.Label { Text = t, AutoSize = true, ForeColor = c, Margin = new WF.Padding(0) }; }

    public static WF.Button Btn(string t, bool main, EventHandler click)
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

    public static IntPtr Main { get { return current == null ? IntPtr.Zero : current.Handle; } }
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
    class Req { public string Method, Path, Pin = "", Phone = "", Agent = "", Host = "", Version = "", Editor = "", Range = "", Role = "", Body = "", Ip; public bool Local, Secure, English; public Stream Input; public int Left; }
    static int port;
    static volatile string version = "";
    static readonly object saveGate = new object();
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    public static volatile Dictionary<string, object> Config;
    internal static readonly Obs Obs = new Obs();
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

    public static List<Dictionary<string, object>> Autos() { return Items(Config, "automaticas"); }

    public static void CheckAction(string t, object value)
    {
        string v = value as string ?? "";
        if (t == "microfono" && v != "" && v != "si" && v != "no") throw new DeckException("elige qué hacer con el micrófono");
        if (t == "volumen") { int p; if (!int.TryParse(v, out p) || p < 0 || p > 100) throw new DeckException("el volumen va de 0 a 100"); return; }
        if (t == "microfono" || t == "bloquear" || t == "visor" || t == "raton" || t == "pantalla" || t == "midi" || t == "panelobs" || t == "panelatem" || t == "luz" || t == "presentador" || t == "puesto" || t == "ventanas" || t == "control" || t == "enviar" || t == "carpeta" || t == "revisar") return;
        if (t == "intercom") { Crew.Check(v); return; }
        if (t == "escaleta") { Rundown.Check(value); return; }
        var tool = Tool.Find(t); if (tool != null) { tool.Check(v); return; }
        if (t == "rotulos") { Graphic.Check(value); return; }
        if (t == "marcador") { Score.Check(v); return; }
        if (t == "rotulo") { Graphic.CheckStep(v); return; }
        if (t == "inicio") { Graphic.CheckCount(v); return; }
        if (t == "logo") { if (v != "" && v != "si" && v != "no") throw new DeckException("elige qué hacer con el logo"); return; }
        if (t == "realizacion") { Director.Check(v); return; }
        if (t == "mensaje") { Stage.Check(v); return; }
        if (t == "atem") { Atem.Check(v); return; }
        if (t == "salida") { Endpoints.Check(v); return; }
        if (t == "brillo") { int b; if (!int.TryParse(v, out b) || b < 5 || b > 100) throw new DeckException("el brillo va de 5 a 100"); return; }
        if (t == "audio") { Sounds.Check(v); return; }
        if (t == "contador") { Counters.Check(v); return; }
        if (t == "momento") { Moments.Check(v); return; }
        if (t == "video") { Player.Check(v); return; }
        if (t == "mando") { Gamepad.Check(value); return; }
        if (t == "chat") { Chat.Check(v); return; }
        if (t == "nivel") { Level.Check(v); return; }
        if (t == "nota")
        {
            if (v.Trim() == "") throw new DeckException("escribe la nota");
            if (v.Length > 20000) throw new DeckException("la nota puede tener 20 000 letras como mucho");
            return;
        }
        if (t == "energia") { if (Array.IndexOf(Power.Kinds, v) < 0) throw new DeckException("elige qué hacer con el PC"); return; }
        if (t == "macro")
        {
            var steps = value as System.Collections.IEnumerable;
            if (steps == null || value is string) throw new DeckException("la macro no tiene pasos");
            int n = 0, wait = 0, ms;
            foreach (var o in steps)
            {
                n++;
                string s = o as string ?? "";
                string kind, arg; Macros.Split(s, out kind, out arg);
                if (kind == "esperarobs") continue;
                if (kind == "macro") throw new DeckException("una macro no puede contener otra");
                if (kind == "visor" || kind == "raton" || kind == "pantalla" || kind == "midi" || kind == "panelobs" || kind == "panelatem" || kind == "luz" || kind == "presentador" || kind == "puesto" || kind == "intercom" || kind == "escaleta" || kind == "rotulos" || kind == "marcador" || kind == "inicio" || kind == "realizacion" || kind == "ventanas" || kind == "control" || kind == "enviar" || kind == "nota" || kind == "video" || kind == "mando" || kind == "chat" || kind == "nivel" || kind == "revisar" || kind == "carpeta" || kind == "energia" || kind == "info" || kind == "tiempo" || Tool.Find(kind) != null && !Tool.Find(kind).Quick) throw new DeckException("una macro no puede usar funciones que se abren en el teléfono, temporizadores ni energía");
                if (kind != "esperar") { CheckAction(kind, arg); continue; }
                if (!int.TryParse(arg, out ms) || ms < 0 || ms > Macros.MostWait || (wait += ms) > Macros.MostWait) throw new DeckException("las esperas deben sumar como mucho 60 segundos");
            }
            if (n == 0) throw new DeckException("la macro no tiene pasos");
            return;
        }
        if (t == "tiempo") { Timers.Parse(v); return; }
        if (t == "info") { Info.Check(v); return; }
        if (t != "teclas" && t != "texto" && t != "abrir" && t != "obs") throw new DeckException("acción desconocida");
        if (v.Trim() == "") throw new DeckException(t == "teclas" ? "falta el atajo" : t == "texto" ? "falta el texto" : t == "abrir" ? "falta el programa o la web" : "falta la acción de OBS");
        if (t == "teclas") Keys.Parse(v);
        if (t == "obs") Obs.Check(v);
    }

    // Segunda función de un botón, al mantenerlo pulsado, o null.
    public static Dictionary<string, object> Hold(Dictionary<string, object> b)
    {
        object v;
        return b.TryGetValue("largo", out v) ? v as Dictionary<string, object> : null;
    }

    // Una carpeta es una página con "carpeta" (su clave). La abren los botones que tienen esa clave como valor.
    static int Folder(List<Dictionary<string, object>> pages, Dictionary<string, object> b)
    {
        string id = b != null && Json.Str(b, "tipo") == "carpeta" ? Json.Str(b, "valor") : "";
        return id == "" ? -1 : pages.FindIndex(p => Json.Str(p, "carpeta") == id);
    }

    // Página desde la que se abre una carpeta, para poder volver. Prefiere una página normal.
    static int Parent(List<Dictionary<string, object>> pages, int n)
    {
        int res = -1;
        for (int i = 0; i < pages.Count; i++)
        {
            if (i == n || Json.Str(pages[i], "generada") == "True" || !Items(pages[i], "botones").Exists(b => Folder(pages, b) == n || Folder(pages, Hold(b)) == n)) continue;
            if (Json.Str(pages[i], "carpeta") == "") return i;
            if (res < 0) res = i;
        }
        return res >= 0 ? res : Math.Max(0, pages.FindIndex(p => Json.Str(p, "carpeta") == ""));
    }

    // Para un teléfono limitado: la primera página suya que abre esta carpeta.
    static int ParentOf(List<Dictionary<string, object>> pages, int n)
    {
        int best = Parent(pages, n); if (only.Pages.Contains(best)) return best;
        for (int i = 0; i < pages.Count; i++) if (i != n && only.Pages.Contains(i) && Items(pages[i], "botones").Exists(b => Folder(pages, b) == n || Folder(pages, Hold(b)) == n)) return i;
        return -1;
    }

    static void Validate(Dictionary<string, object> c)
    {
        var pages = c == null ? new List<Dictionary<string, object>>() : Items(c, "paginas");
        if (pages.Count == 0) throw new DeckException("Debe haber al menos una página");
        if (pages.TrueForAll(p => Json.Str(p, "carpeta") != "")) throw new DeckException("Debe haber al menos una página que no sea una carpeta");
        foreach (var p in pages)
            foreach (var b in Items(p, "botones"))
            {
                object v; b.TryGetValue("valor", out v);
                bool second = false;
                try
                {
                    CheckAction(Json.Str(b, "tipo"), v);
                    if (Json.Str(b, "tipo") == "carpeta" && Folder(pages, b) < 0) throw new DeckException("elige una carpeta");
                    var hold = Hold(b);
                    if (hold == null) continue;
                    second = true;
                    if (Json.Str(hold, "tipo") == "nivel") throw new DeckException("un deslizador no puede ser la segunda función");
                    hold.TryGetValue("valor", out v);
                    CheckAction(Json.Str(hold, "tipo"), v);
                    if (Json.Str(hold, "tipo") == "carpeta" && Folder(pages, hold) < 0) throw new DeckException("elige una carpeta");
                }
                catch (DeckException e) { throw new DeckException("«" + Json.Str(b, "texto") + "» en " + Json.Str(p, "nombre") + (second ? ", al mantener pulsado: " : ": ") + e.Message); }
            }
        Graphic.CheckStyle(Json.Obj(c, "graficos"));
        Brand.Check(Json.Obj(c, "marca"));
        var link = Json.Obj(Json.Obj(c, "atem"), "escenas"); int input;
        if (link != null) foreach (var one in link) if (!int.TryParse(one.Value as string ?? "" + one.Value, out input) || input < 0 || input > 65535) throw new DeckException("Cámara según la escena: elige una cámara para «" + one.Key + "»");
        var autos = Items(c, "automaticas");
        if (autos.Count > 30) throw new DeckException("Puede haber 30 acciones automáticas como mucho");
        for (int i = 0; i < autos.Count; i++)
            try { Auto.Check(autos[i]); }
            catch (DeckException e) { throw new DeckException("Acción automática " + (i + 1) + ": " + e.Message); }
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
            var old1 = Config; var was = Items(Config, "paginas");
            LoadConfig();
            Copies.Keep(text);
            var now = Items(Config, "paginas");
            if (was.Count == now.Count && Json.Str(old1, "perfil") == Json.Str(Config, "perfil")) for (int i = 0; i < was.Count; i++)
            {
                string old = Json.Str(was[i], "nombre"), name = Json.Str(now[i], "nombre");
                if (old != name && !now.Exists(p => Json.Str(p, "nombre") == old) && !was.Exists(p => Json.Str(p, "nombre") == name)) Phones.Renamed(old, name);
            }
        }
    }

    // Cambia solo la dirección del ATEM y conserva todo lo demás.
    public static void SaveAtem(string address) { SaveAtem("direccion", address); }
    public static void SaveAtem(string key, object value)
    {
        lock (saveGate)
        {
            LoadConfig();
            string from = version;
            var c = Json.Parse(Json.Write(Config));
            var a = Json.Obj(c, "atem");
            if (a == null) c["atem"] = a = new Dictionary<string, object>();
            a[key] = value;
            Save(Json.Write(c), from);
        }
    }

    public static void Change(Action<Dictionary<string, object>> act)
    {
        lock (saveGate)
        {
            LoadConfig(); string from = version; var c = Json.Parse(Json.Write(Config)); act(c); Save(Json.Write(c), from); Counters.Sync();
        }
    }

    // Cambia un ajuste de la conexión con OBS; con null, lo quita.
    public static void SaveObs(string key, object value)
    {
        lock (saveGate)
        {
            LoadConfig();
            string from = version;
            var c = Json.Parse(Json.Write(Config));
            var o = Json.Obj(c, "obs");
            if (o == null) c["obs"] = o = new Dictionary<string, object> { { "direccion", "ws://127.0.0.1:4455" }, { "clave", "" } };
            if (value == null) o.Remove(key); else o[key] = value;
            Save(Json.Write(c), from);
        }
    }

    // Lo que cambia en el teléfono: los botones guardados y las páginas «Mi OBS» y «Mi ATEM».
    static string PanelVersion { get { return version + ObsPage.Stamp + AtemPage.Stamp + Favs.Stamp; } }

    // Cambia solo la contraseña de OBS y conserva todo lo demás.
    public static void SaveObsKey(string key)
    {
        lock (saveGate)
        {
            LoadConfig(); // lo último que haya guardado el editor
            string from = version;
            var c = Json.Parse(Json.Write(Config));
            var o = Json.Obj(c, "obs");
            if (o == null) c["obs"] = o = new Dictionary<string, object> { { "direccion", "ws://127.0.0.1:4455" } };
            o["clave"] = key;
            Save(Json.Write(c), from);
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
            Counters.Sync();
            return Json.Write(new Dictionary<string, object> { { "version", version } });
        }
        if (r.Method == "POST" && r.Path == "/api/editor/imagen") return Json.Write(new Dictionary<string, object> { { "nombre", Images.Add(r.Body) } });
        if (r.Method == "GET" && r.Path.StartsWith("/api/editor/imagen/")) return Json.Write(new Dictionary<string, object> { { "png", Images.Get(r.Path.Substring(19)) } });
        if (r.Method == "POST" && r.Path.StartsWith("/api/editor/sonido/") && r.Input != null) return Json.Write(Sounds.Add(r.Input, ref r.Left, r.Path.Substring(19)));
        if (r.Method == "GET" && r.Path.StartsWith("/api/editor/sonido/")) return Sounds.Get(r.Path.Substring(19));
        if (r.Method == "POST" && r.Path == "/api/editor/grabar") { Recorder.Start(); return "{\"ok\":true}"; }
        if (r.Method == "POST" && r.Path == "/api/editor/grabar/fin") { Recorder.Stop(false); return "{\"ok\":true}"; }
        if (r.Method == "GET" && r.Path == "/api/editor/grabar") return Json.Write(Recorder.State());
        if (r.Method == "POST" && r.Path == "/api/editor/info") { var one = Info.Get(r.Body); return Json.Write(new Dictionary<string, object> { { "v", one.Text }, { "detalle", one.Detail } }); }
        if (r.Method == "POST" && r.Path == "/api/editor/ciudad") return Json.Write(Info.Cities(r.Body));
        if (r.Method == "GET" && r.Path == "/api/editor/discos") return Json.Write(Info.Disks());
        if (r.Method == "GET" && r.Path == "/api/editor/midi") return Json.Write(MidiPort.Names());
        if (r.Method == "GET" && r.Path == "/api/editor/apps") return Json.Write(Apps.List());
        if (r.Method == "GET" && r.Path == "/api/editor/atem") return Json.Write(Atem.Panel());
        // Prueba del micrófono del intercom: solo devuelve su nivel. No se envía a nadie.
        if (r.Method == "POST" && r.Path == "/api/editor/microfono")
        {
            Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            string mic = Json.Str(q, "id"); long at; long.TryParse(Json.Str(q, "t"), out at);
            if (mic != "") Endpoints.Check(mic);
            Voice.Hold("editor", at, Json.Str(q, "on") == "True", -1, mic);
            return Json.Write(new Dictionary<string, object> { { "abierto", Voice.On }, { "nivel", Voice.Level }, { "fallo", Voice.Failed } });
        }
        if (r.Method == "GET" && r.Path == "/api/editor/dispositivos") return Json.Write(new Dictionary<string, object> { { "salidas", Endpoints.List(false) }, { "micros", Endpoints.List(true) } });
        if (r.Method == "GET" && r.Path == "/api/editor/mando") return Json.Write(new Dictionary<string, object> { { "xbox", XPad.Ready } });
        if (r.Method == "GET" && r.Path == "/api/editor/ventanas") return Json.Write(Front.Open());
        if (r.Method == "POST" && r.Path == "/api/editor/icono")
            return Json.Write(new Dictionary<string, object> { { "png", Icons.Get(r.Body) } });
        if (r.Method == "GET" && r.Path == "/api/editor/ndi") return Json.Write(Ndi.State());
        if (r.Path == "/api/editor/graficos")
        {
            // OBS en este PC usa la dirección corta; en otro, la de la red con su clave.
            var ips = LocalIps(); string url = Obs.Here || ips.Count == 0 ? "http://127.0.0.1:" + port + "/grafico" : "http://" + ips[0] + ":" + port + Graphic.Url;
            if (r.Method == "GET") return Json.Write(new Dictionary<string, object> { { "url", url }, { "visto", Graphic.Seen } });
            if (r.Method == "POST") { string where; try { where = Json.Str(Json.Parse(r.Body), "escena"); } catch (Exception) { where = ""; } return Json.Write(new Dictionary<string, object> { { "n", Obs.AddGraphic(where, url) } }); }
        }
        if (r.Method == "GET" && r.Path == "/api/editor/obs") return Json.Write(Obs.Names());
        if (r.Method == "GET" && r.Path.StartsWith("/api/editor/contador/"))
        {
            string key = r.Path.Substring(21);
            return Json.Write(new Dictionary<string, object> { { "archivo", Counters.FileOf(key) }, { "n", Counters.Get(key) } });
        }
        if (r.Method == "GET" && r.Path == "/api/editor/capitulos") return Json.Write(new Dictionary<string, object> { { "lista", Chapters.List() } });
        if (r.Method == "GET" && r.Path == "/api/editor/informes") return Json.Write(new Dictionary<string, object> { { "lista", Report.List() } });
        if (r.Method == "POST" && r.Path == "/api/editor/momentos") return Json.Write(new Dictionary<string, object> { { "archivo", Moments.Show() } });
        if (r.Path == "/api/editor/bienvenida")
        {
            if (r.Method == "POST")
            {
                if (r.Body == "obs") Window.Do(ObsForm.Go); else if (r.Body == "atem") Window.Do(AtemForm.Go); else throw new DeckException("Orden desconocida");
                return "{\"ok\":true}";
            }
            string at = Window.Address, qr = "";
            if (at.StartsWith("http")) using (var img = Qr.Draw(at + "/#" + pin, 6)) using (var ms = new MemoryStream()) { img.Save(ms, Dr.Imaging.ImageFormat.Png); qr = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()); }
            return Json.Write(new Dictionary<string, object> { { "direccion", at }, { "pin", pin }, { "qr", qr }, { "conectados", Phones.Live() }, { "autorizados", Phones.All().Count }, { "obs", Obs.Connected }, { "atem", Atem.Connected }, { "version", version } });
        }
        if (r.Path == "/api/editor/perfiles")
        {
            if (r.Method == "POST")
            {
                Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { q = null; } string name = Json.Str(q, "nombre"), what = Json.Str(q, "que");
                if (what == "nuevo") Profiles.New(name, Json.Str(q, "copia") == "True"); else if (what == "usar") { LoadConfig(); if (r.Version != version) throw new DeckException("Guarda antes los cambios"); Profiles.Use(name); } else if (what == "borrar") Profiles.Remove(name); else throw new DeckException("Orden desconocida");
            }
            return Json.Write(new Dictionary<string, object> { { "lista", Profiles.List() }, { "actual", Profiles.Current } });
        }
        // Código QR que ya dice la función, y la cámara si es del ATEM. El permiso se da igual en este PC.
        if (r.Method == "GET" && r.Path.StartsWith("/api/editor/entrada/"))
        {
            var p = r.Path.Substring(20).Split('-'); int cam = 0; var role = Role.Find(p[0]); if (role == null || p.Length > 1 && (!int.TryParse(p[1], out cam) || cam < 1 || cam > 65535)) throw new DeckException("Esa función no existe");
            string at = Window.Address; if (!at.StartsWith("http")) throw new DeckException("Este PC no está conectado a ninguna red");
            using (var img = Qr.Draw(at + "/#" + pin + role.Id[0] + (cam > 0 ? cam.ToString() : ""), 6)) using (var ms = new MemoryStream()) { img.Save(ms, Dr.Imaging.ImageFormat.Png); return Json.Write(new Dictionary<string, object> { { "qr", "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()) } }); }
        }
        if (r.Method == "GET" && r.Path == "/api/editor/diagnostico") return Json.Write(Health.Get());
        if (r.Path == "/api/editor/telefonos")
        {
            if (r.Method == "POST") { Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { q = null; } Phones.Change(q); }
            var names = new List<object>();
            foreach (var p in Pages()) if (Json.Str(p, "carpeta") == "") names.Add(Json.Str(p, "nombre"));
            return Json.Write(Phones.State(names));
        }
        if (r.Method == "GET" && r.Path == "/api/editor/copias") return Json.Write(Copies.List());
        if (r.Method == "GET" && r.Path.StartsWith("/api/editor/copias/")) return Copies.Get(r.Path.Substring(19));
        if (r.Method == "GET" && r.Path == "/api/editor/sonando") return Json.Write(Audio.Exes());
        if (r.Method == "GET" && r.Path == "/api/editor/automaticas") return Json.Write(Auto.Results());
        if (r.Method == "POST" && r.Path == "/api/editor/automaticas/probar")
        {
            Dictionary<string, object> a;
            try { a = Json.Parse(r.Body); } catch (Exception) { throw new DeckException("Los datos no son válidos"); }
            Auto.Check(a);
            Auto.Do(a, 0);
            return "{\"ok\":true}";
        }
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

    public static List<Dictionary<string, object>> Items(Dictionary<string, object> from, string key)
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
        var res = c.ContainsKey("paginas") ? Items(c, "paginas") : new List<Dictionary<string, object>> { c };
        ObsPage.Put(res, p => Items(p, "botones"));
        AtemPage.Put(res);
        Favs.Put(res, p => Items(p, "botones"));
        if (only != null && only.Role != null) res.Add(only.Role.Page()); // detrás de todas: los números de los demás botones no cambian
        return res;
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

    public static void Run(string t, object value)
    {
        string v = value == null ? "" : value.ToString();
        if (t == "teclas") Keys.Press(v);
        else if (t == "texto") Keys.Type(v);
        else if (t == "obs") Obs.Do(v);
        else if (Tool.Find(t) != null) { if (Tool.Find(t).Press(v) == null) throw new DeckException("Esta función se abre desde el teléfono"); }
        else if (t == "microfono") { if (v == "" || Audio.Muted(true) != (v == "no")) Audio.ToggleMute(true); }
        else if (t == "volumen") Audio.SetVolume(int.Parse(v));
        else if (t == "bloquear") Sys.LockWorkStation();
        else if (t == "abrir")
        {
            try { using (Process.Start(new ProcessStartInfo(v) { UseShellExecute = true })) { } }
            catch (Exception) { throw new DeckException("No se pudo abrir: " + v); }
        }
        else if (t == "macro")
        {
            Macros.Run(value, delegate { return false; });
        }
        else if (t == "audio") Sounds.Play(v, false);
        else if (t == "contador") Counters.Add(v);
        else if (t == "video") { if (v == "" || v == "buscar" || v == "lista" || v == "favoritos") throw new DeckException("Esta función se abre desde el teléfono"); Player.Do(v); }
        else if (t == "momento") Moments.Add(v);
        else if (t == "mensaje") Stage.Send(v);
        else if (t == "rotulo") Graphic.Step(v);
        else if (t == "inicio") Graphic.Toggle(v);
        else if (t == "logo") Graphic.SetLogo(v);
        else if (t == "salida") Endpoints.Use(v);
        else if (t == "realizacion") Director.Toggle(v);
        else if (t == "atem") Atem.Do(v);
        else if (t == "brillo") Bright.Set(0, int.Parse(v));
        else if (t == "energia") Power.Toggle(v);
        else if (t == "tiempo") throw new DeckException("El temporizador se inicia desde el teléfono");
        else if (t == "nivel") Level.Toggle(v);
        else if (t == "raton" || t == "mando" || t == "revisar" || t == "pantalla" || t == "midi" || t == "panelobs" || t == "panelatem" || t == "luz" || t == "presentador" || t == "puesto" || t == "intercom" || t == "escaleta" || t == "rotulos" || t == "marcador" || t == "ventanas" || t == "control" || t == "enviar" || t == "nota" || t == "chat" || t == "carpeta" || t == "info") throw new DeckException("Esta función se abre desde el teléfono");
        else if (t == "visor") throw new DeckException("El visor se abre desde el teléfono");
        else throw new DeckException("Tipo de botón desconocido: " + t);
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    public static string Pin { get { return pin; } }
    public static string EditorPage { get { return "http://127.0.0.1:" + port + "/editor"; } }
    public static void Log(string s) { Diary.Add(s, 500); try { Console.WriteLine(s); } catch (IOException) { } }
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
        AppDomain.CurrentDomain.UnhandledException += (o, e) => Diary.Add("ERROR GRAVE: " + e.ExceptionObject, 4000);
        WF.Application.ThreadException += (o, e) => Diary.Add("ERROR: " + e.Exception, 4000);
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

        Log("MiDeck " + Updates.Version + " abierto.");
        Copies.Keep(File.ReadAllText(Path.Combine(Dir, "config.json"), Encoding.UTF8));
        Phones.Load();
        ObsPage.Load();
        AtemPage.Load();
        Favs.Load();
        new Thread(Obs.Loop) { IsBackground = true }.Start();
        new Thread(Atem.Loop) { IsBackground = true }.Start();
        Sounds.Clean();
        Counters.Sync();
        new Thread(Auto.Loop) { IsBackground = true }.Start();
        new Thread(Sys.Loop) { IsBackground = true }.Start();
        new Thread(Media.Loop) { IsBackground = true }.Start();
#if !PRUEBA
        if (!local)
#endif
        new Thread(Updates.Loop) { IsBackground = true }.Start();
        int few, ports; ThreadPool.GetMinThreads(out few, out ports); ThreadPool.SetMinThreads(Math.Max(few, 256), ports); // cada conexión abierta ocupa un hilo
        ThreadPool.QueueUserWorkItem(delegate { if (Safe.Cert == null) Log("El micrófono de los teléfonos no se podrá usar."); });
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
        Tape.Finish();
        Favs.Save(true);
        Log("MiDeck cerrado.");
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

    // Las páginas grandes se guardan comprimidas, y el navegador solo las vuelve a bajar si han cambiado.
    class Packed { public DateTime When; public long Size; public byte[] Data; public string Tag; }
    static readonly Dictionary<string, Packed> Kept = new Dictionary<string, Packed>();

    static Packed Keep(string name, bool english)
    {
        string id = name + (english ? " en" : "");
        var f = new FileInfo(Path.Combine(Dir, name)); Packed p;
        lock (Kept)
        {
            if (Kept.TryGetValue(id, out p) && p.When == f.LastWriteTimeUtc && p.Size == f.Length) return p;
            p = new Packed { When = f.LastWriteTimeUtc, Size = f.Length };
            var raw = File.ReadAllBytes(f.FullName); if (english) { string t = Encoding.UTF8.GetString(raw); raw = Encoding.UTF8.GetBytes(name.EndsWith(".js") ? Lang.Script(t) : Lang.Page(t)); } p.Data = Squeeze(raw);
            using (var sha = SHA1.Create()) p.Tag = "\"" + Convert.ToBase64String(sha.ComputeHash(raw)).Substring(0, 20) + "\"";
            return Kept[id] = p;
        }
    }

    // Lo que ve el público va en el idioma del editor; lo demás, en el de cada navegador.
    static string Translate(Req r, string type, string body)
    {
        bool open = r.Path.StartsWith("/p/") || r.Path.StartsWith("/grafico");
        if (r.Path == "/editor" && r.Local) Lang.Choose(r.English);
        if (body == null || !(open ? Lang.Pc : r.English)) return body;
        try { return type == "text/html" ? Lang.Page(body) : type == "application/javascript" ? Lang.Script(body) : open && r.Path.StartsWith("/grafico") ? body : Lang.Answer(r.Path, body); }
        catch (Exception e) { Log("Traducción: " + e.Message); return body; }
    }
    static readonly ConditionalWeakTable<Stream, object> EnglishLive = new ConditionalWeakTable<Stream, object>();

    static byte[] Squeeze(byte[] b)
    {
        using (var m = new MemoryStream())
        {
            using (var z = new System.IO.Compression.GZipStream(m, System.IO.Compression.CompressionLevel.Optimal)) z.Write(b, 0, b.Length);
            return m.ToArray();
        }
    }

    static int talking; // conexiones abiertas

    // Una misma conexión sirve para muchas peticiones: abrir una por cada pulsación costaba uno o varios viajes más por la Wi-Fi.
    static void Serve(TcpClient client)
    {
        bool many = Interlocked.Increment(ref talking) > 220;
        try
        {
            using (client)
            {
                client.NoDelay = true;
                client.ReceiveTimeout = client.SendTimeout = 5000;
                var ip = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
                if (!IsPrivate(ip)) return;
                // Una conexión cifrada empieza siempre por el byte 0x16.
                Stream net = client.GetStream(); bool secure = false; var peek = new byte[1];
                if (client.Client.Receive(peek, 1, SocketFlags.Peek) == 1 && peek[0] == 0x16)
                {
                    if (Safe.Cert == null) return;
                    var ssl = new SslStream(net, false); ssl.AuthenticateAsServer(Safe.Cert, false, SslProtocols.Tls12, false);
                    net = ssl; secure = true;
                }
                var s = new BufferedStream(net);
                for (bool again = false, keep = true; keep; again = true)
                {
                client.ReceiveTimeout = again ? 20000 : 5000; // entre una petición y otra puede callar un rato
                int start = s.ReadByte(); if (start < 0) return;
                client.ReceiveTimeout = 5000;
                var first = ((char)start + ReadLine(s)).Split(' ');
                if (first.Length < 2) return;
                keep = !many && first.Length > 2 && first[2] == "HTTP/1.1"; bool gzip = false; string had = "";
                var r = new Req { Method = first[0], Path = first[1].Split('?')[0], Ip = ip.ToString(), Local = IPAddress.IsLoopback(ip), Secure = secure };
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
                    if (name == "x-telefono") r.Phone = val;
                    if (name == "x-funcion") r.Role = val;
                    if (name == "cookie") r.English = val.Contains("idioma=en");
                    if (name == "user-agent") r.Agent = val;
                    if (name == "sec-websocket-key") key = val;
                    if (name == "origin") origin = val.ToLowerInvariant();
                    if (name == "host") r.Host = val.ToLowerInvariant();
                    if (name == "x-version") r.Version = val;
                    if (name == "x-editor") r.Editor = val;
                    if (name == "range") r.Range = val;
                    if (name == "connection" && val.ToLowerInvariant().Contains("close")) keep = false;
                    if (name == "transfer-encoding") keep = false; // no se sabría dónde acaba
                    if (name == "accept-encoding") gzip = val.ToLowerInvariant().Contains("gzip");
                    if (name == "if-none-match") had = val;
                    if (name == "content-length") int.TryParse(val, out len);
                }
                if (key != "" && (r.Path == "/api/ndi/vivo" || r.Path == "/api/raton" || r.Path == "/api/mando" || r.Path == "/api/midi" || r.Path == "/api/obs/sonido" || r.Path == "/api/puesto" || r.Path == "/api/voz")) { Live(client, s, net, r, key, origin); return; }
                if (len < 0) return;
                int max = r.Local ? 1 << 20 : r.Path == "/api/enviar/texto" ? 1 << 17 : 4096;
                // Las fotos se leen después de comprobar el permiso, y van directas al disco.
                if (r.Method == "POST" && (r.Path == "/api/enviar/foto" || (r.Local && r.Path.StartsWith("/api/editor/sonido/")))) { r.Input = s; r.Left = Math.Max(0, len); client.ReceiveTimeout = 15000; }
                else using (var ms = new MemoryStream())
                {
                    for (int i = 0, b; i < Math.Min(len, max) && (b = s.ReadByte()) >= 0; i++) ms.WriteByte((byte)b);
                    r.Body = Encoding.UTF8.GetString(ms.ToArray());
                }

                if (r.Input != null || len > max) keep = false; // puede quedar algo sin leer
                string type = "application/json";
                int code = 200;
                string body = null;
                var picture = r.Method == "GET" ? HomeIcon.Get(r.Path) ?? Still.Get(r.Path) : null;
                var page = !gzip || r.Method != "GET" ? null : r.Path == "/" ? Keep("index.html", r.English) : r.Path == "/iconos.js" ? Keep("iconos.js", r.English) : null;
                try { if (picture == null && page == null) try { if (r.Method != "GET") Interlocked.Increment(ref moves); body = Route(r, ref type, ref code); } finally { if (r.Method != "GET") Interlocked.Increment(ref moves); } }
                catch (DeckException e)
                {
                    if (code == 200) code = 400;
                    if (code == 400 && r.Path.StartsWith("/api/pulsar/")) Program.Log("Un botón no funcionó: " + e.Message);
                    var err = new Dictionary<string, object> { { "error", e.Message } };
                    if (e is WaitException) err["espera"] = ((WaitException)e).Code;
                    body = Json.Write(err);
                    // Sin leer lo que falta, el teléfono vería un corte en vez del motivo.
                    if (r.Input != null && r.Left <= Share.Max + (1 << 20))
                    {
                        var skip = new byte[65536];
                        for (int k; r.Left > 0 && (k = s.Read(skip, 0, Math.Min(skip.Length, r.Left))) > 0;) r.Left -= k;
                    }
                }
                if (page != null) type = r.Path == "/" ? "text/html" : "application/javascript";
                var data = page != null ? page.Data : picture ?? Encoding.UTF8.GetBytes(Translate(r, type, body));
                string part = "", extra = page != null ? "\r\nContent-Encoding: gzip\r\nVary: Accept-Encoding\r\nETag: " + page.Tag : "";
                if (page != null && had.Contains(page.Tag)) { code = 304; data = new byte[0]; }
                else if (page == null && picture == null && gzip && data.Length > 4000) { data = Squeeze(data); extra = "\r\nContent-Encoding: gzip"; }
                if (r.Path == "/quieto.mp4" && picture != null)
                {
                    // El iPhone solo reproduce un vídeo si puede pedirlo por trozos.
                    part = "\r\nAccept-Ranges: bytes"; int from, to;
                    var m = System.Text.RegularExpressions.Regex.Match(r.Range, @"^bytes=(\d{1,9})-(\d{0,9})\z");
                    if (m.Success && (from = int.Parse(m.Groups[1].Value)) < data.Length)
                    {
                        to = m.Groups[2].Value == "" ? data.Length - 1 : Math.Min(data.Length - 1, int.Parse(m.Groups[2].Value));
                        if (to >= from)
                        {
                            part += "\r\nContent-Range: bytes " + from + "-" + to + "/" + data.Length; code = 206;
                            var cut = new byte[to - from + 1]; Buffer.BlockCopy(data, from, cut, 0, cut.Length); data = cut;
                        }
                    }
                }
                var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " X\r\nContent-Type: " + (part != "" ? "video/mp4" : picture != null ? "image/png" : type + "; charset=utf-8") +
                    (code == 304 ? "" : "\r\nContent-Length: " + data.Length) + part + extra +
                    "\r\nCache-Control: " + (page != null ? "no-cache" : "no-store") + "\r\nX-Frame-Options: DENY\r\nConnection: " + (keep ? "keep-alive\r\nKeep-Alive: timeout=15" : "close") + "\r\n\r\n");
                var all = new byte[head.Length + data.Length]; Buffer.BlockCopy(head, 0, all, 0, head.Length); Buffer.BlockCopy(data, 0, all, head.Length, data.Length);
                net.Write(all, 0, all.Length); // de una vez, para que quepa en menos paquetes
                }
            }
        }
        catch (IOException) { }
        catch (SocketException) { }
        catch (AuthenticationException) { } // el teléfono aún no ha aceptado el certificado
        catch (ObjectDisposedException) { }
        catch (Exception e) { Program.Log("Error: " + e.Message); }
        finally { Interlocked.Decrement(ref talking); }
    }

    class Panel { public string Text; public DateTime At; public int Turn; }
    static readonly Dictionary<string, Panel> panels = new Dictionary<string, Panel>();
    static int moves; // cambia con cada orden: lo guardado antes ya no vale
    static string PanelState()
    {
        int vol = -1; bool mute = false, mic = false;
        try { vol = Audio.Volume(); mute = Audio.Muted(false); } catch (DeckException) { }
        try { mic = Audio.Muted(true); } catch (DeckException) { }
        var act = new List<bool>();
        var left = new Dictionary<string, object>(); var data = new Dictionary<string, object>();
        var levels = new Dictionary<string, object>(); var next = new List<int>(); Dictionary<string, int[]> apps = null;
        foreach (var b in Buttons())
        {
            if (only != null && !only.Buttons.Contains(act.Count)) { act.Add(false); continue; }
            string t = Json.Str(b, "tipo");
            int rest = t == "tiempo" ? Timers.Left(Json.Str(b, "texto"), Json.Str(b, "valor")) : -1;
            var hold = Hold(b);
            if (rest < 0 && hold != null && Json.Str(hold, "tipo") == "tiempo") rest = Timers.Left(Json.Str(hold, "texto"), Json.Str(hold, "valor"));
            if (t == "inicio") { rest = Graphic.Left(Json.Str(b, "valor")); if (rest == 0) rest = -1; }
            if (rest >= 0) left[act.Count.ToString()] = rest;
            if (t == "contador") data[act.Count.ToString()] = new Dictionary<string, object> { { "v", Counters.Get(Json.Str(b, "valor")).ToString() }, { "alto", false } };
            if (t == "info") { var one = Info.Get(Json.Str(b, "valor")); data[act.Count.ToString()] = new Dictionary<string, object> { { "v", one.Text }, { "alto", one.High } }; }
            if (t == "nivel") levels[act.Count.ToString()] = Level.State(Json.Str(b, "valor"), ref apps);
            if (t == "obs" && Obs.IsNext(Json.Str(b, "valor"))) next.Add(act.Count);
            object raw; b.TryGetValue("valor", out raw);
            act.Add(t == "microfono" ? mic : Tool.Find(t) != null ? Tool.Find(t).On(Json.Str(b, "valor")) : t == "macro" ? Macros.On(raw) : t == "salida" ? Endpoints.On(Json.Str(b, "valor")) : t == "atem" ? Atem.On(Json.Str(b, "valor")) : t == "mensaje" ? Stage.On(Json.Str(b, "valor")) : t == "intercom" ? Crew.Calling : t == "escaleta" ? Rundown.On(b) : t == "rotulos" ? Graphic.On(raw) : t == "marcador" ? Score.On(b) : t == "logo" ? Graphic.LogoOn : t == "inicio" ? Graphic.Left(Json.Str(b, "valor")) >= 0 : t == "realizacion" ? Director.On(Json.Str(b, "valor")) : t == "obs" ? Obs.IsActive(Json.Str(b, "valor")) : t == "energia" ? Power.Pending == Json.Str(b, "valor") : rest >= 0 || (t == "audio" && Sounds.On(Json.Str(b, "valor"))) || (Json.Str(hold, "tipo") == "audio" && Sounds.On(Json.Str(hold, "valor"))));
        }
        int game = Gamepad.For(Buttons()); if (only != null && !only.Buttons.Contains(game)) game = -1;
        return Json.Write(new Dictionary<string, object> { { "version", ShownVersion }, { "obs", Obs.Connected }, { "atem", Atem.Address == "" ? null : (object)Atem.Connected }, { "avisos", Warnings() }, { "macro", Macros.Fail() }, { "activos", act }, { "tiempos", left }, { "datos", data }, { "niveles", levels }, { "previos", next }, { "pagina", Place(AutoPage()) }, { "mando", game },
            { "volumen", vol }, { "silencio", mute }, { "cpu", Sys.Cpu }, { "ram", Sys.Ram() },
            { "hora", DateTime.Now.ToString("HH:mm") }, { "fecha", DateTime.Now.ToString("dddd, d 'de' MMMM", Spanish) }, { "media", only == null || only.Sound ? Media.State() : null } });
    }

    // Vídeo NDI y ratón táctil por WebSocket: una sola conexión continua. El teléfono manda primero su PIN.
    // Con el vídeo, después manda un aviso por cada imagen mostrada.
    static void Live(TcpClient client, Stream s, Stream net, Req r, string key, string origin)
    {
        if (origin != "" && origin != (r.Secure ? "https://" : "http://") + r.Host) return; // otra web no puede usarlo
        client.NoDelay = true;
        string accept;
        using (var sha = SHA1.Create()) accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var head = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
        net.Write(head, 0, head.Length);
        if (r.English) EnglishLive.Add(net, r.Path);
        int code = 200, op; only = null; bool counted = false;
        try
        {
            Dictionary<string, object> q;
            var hello = ReadFrame(s, out op);
            try { q = Json.Parse(Encoding.UTF8.GetString(hello)); } catch (Exception) { q = null; }
            if (q == null) throw new DeckException("Los datos no son válidos");
            r.Pin = Json.Str(q, "pin"); r.Phone = Json.Str(q, "telefono");
            string phone = Enter(r, ref code);
            if (phone != "") Phones.Opened(phone, client);
            only = RightsOf(phone); if (!AllowedLive(r.Path, q)) throw new DeckException(NoRight);
            if (r.Path == "/api/raton") { Touch(s); return; }
            if (r.Path == "/api/mando") { Play(s, net, Json.Str(q, "clave"), Json.Str(q, "telefono")); return; }
            if (r.Path == "/api/midi") { Midi(s, Json.Str(q, "puerto")); return; }
            if (r.Path == "/api/obs/sonido")
            {
                if (!Has("panelobs")) throw new DeckException("Añade antes un botón de panel de OBS en el editor");
                bool gone = false;
                new Thread(delegate()
                {
                    try { int o; do ReadFrame(s, out o); while (o != 8); } catch (Exception) { }
                    gone = true;
                }) { IsBackground = true }.Start();
                Obs.Meters(delegate { Thread.MemoryBarrier(); return gone; }, delegate(string t) { try { SendFrame(net, 1, Encoding.UTF8.GetBytes(t)); } catch (Exception) { gone = true; } });
                return;
            }
            if (r.Path == "/api/puesto") { AtPost(s, net, phone == "" ? r.Phone : phone, Json.Str(q, "camara"), Json.Str(q, "nombre"), Json.Str(q, "voz") == "4"); return; }
            if (r.Path == "/api/voz")
            {
                if (!Has("intercom")) throw new DeckException("Añade antes un botón de intercom en el editor");
                var line = Crew.Direct(r.Phone); // la misma clave con la que pide el micrófono del PC
                line.Small = Json.Str(q, "voz") == "4"; OnLine(s, net, line, delegate { return Crew.Listen(line, phone == "" ? r.Phone : phone); }); return;
            }
            string name = Json.Str(q, "fuente");
            bool final = Json.Str(q, "programa") != "";
            if (final && !Has("puesto") && !Has("luz")) throw new DeckException("Añade antes un botón de luz de cámara o de puesto de cámara en el editor");
            int screen = 0;
            if (Json.Str(q, "pantalla") != "")
            {
                if (!Has("pantalla")) throw new DeckException("Añade antes un botón de pantalla del PC en el editor");
                screen = ScreenNumber(Json.Str(q, "pantalla"));
                SendFrame(net, 1, Encoding.ASCII.GetBytes("{\"pantallas\":" + Screens.All().Length + "}"));
            }

            if (final) { Obs.Viewer(1); counted = true; }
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
                var img = final ? Obs.Final(ref n) : screen > 0 ? Screens.Frame(screen, ref n) : Ndi.Frame(name, ref n);
                if (img == null) SendFrame(net, 1, Encoding.ASCII.GetBytes("{}"));
                else SendFrame(net, 2, img);
            }
        }
        catch (DeckException e)
        {
            SendFrame(net, 1, Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> { { "error", e.Message }, { "code", code } })));
            SendFrame(net, 8, new byte[0]);
        }
        finally { Phones.Closed(client); if (counted) Obs.Viewer(-1); }
    }

    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
    static readonly string[] TouchKeys = { "Esc", "Tab", "Izquierda", "Arriba", "Abajo", "Derecha", "Backspace", "Enter",
        "Ctrl+C", "Ctrl+X", "Ctrl+V", "Ctrl+Z", "Ctrl+Y", "Ctrl+A", "Ctrl+S", "Ctrl+F", "Alt+Tab", "Win+Tab", "Win+D", "Win", "F5", "F11" };

    // El ratón y la pantalla dan acceso a todo el PC: solo funcionan si el dueño añadió su botón en el editor.
    static List<string> Warnings()
    {
        var all = new List<string>(Obs.Alerts());
        if (Atem.Lost) all.Add("Se perdió la conexión con el ATEM.");
        return all;
    }

    // Permisos del teléfono que hace la petición; null si puede usarlo todo. Lo que no esté aquí se deniega.
    class Rights { public HashSet<int> Buttons = new HashSet<int>(), Pages = new HashSet<int>(); public List<Dictionary<string, object>> List = new List<Dictionary<string, object>>(); public bool Sound; public string Stamp; public Role Role; }
    [ThreadStatic] static Rights only;

    static Rights RightsOf(string id)
    {
        List<string> names; bool sound;
        if (!Phones.Limited(id, out names, out sound)) return null;
        var all = Pages(); var res = new Rights { Sound = sound, Stamp = "." + Hash(string.Join("\n", names.ToArray()) + "\n" + sound).Substring(0, 8) }; var todo = new Stack<int>();
        for (int i = 0; i < all.Count; i++) if (Json.Str(all[i], "carpeta") == "" && names.Contains(Json.Str(all[i], "nombre"))) todo.Push(i);
        // Con una página van las carpetas que se abren desde ella.
        while (todo.Count > 0)
        {
            int i = todo.Pop(); if (!res.Pages.Add(i)) continue;
            foreach (var b in Items(all[i], "botones")) foreach (int k in new[] { Folder(all, b), Folder(all, Hold(b)) }) if (k >= 0) todo.Push(k);
        }
        res.Role = Phones.RoleOf(id);
        if (res.Role != null) { res.Stamp += res.Role.Id; res.Pages.Add(all.Count); all.Add(res.Role.Page()); } // la misma página que añade Pages()
        int n = 0;
        for (int i = 0; i < all.Count; i++) foreach (var b in Items(all[i], "botones")) { if (res.Pages.Contains(i)) { res.Buttons.Add(n); res.List.Add(b); } n++; }
        return res;
    }

    // Número que tiene la página en el teléfono, o -1 si no la ve.
    static int Place(int page)
    {
        if (only == null || page < 0) return page;
        if (!only.Pages.Contains(page)) return -1;
        int n = 0; foreach (int p in only.Pages) if (p < page) n++;
        return n;
    }
    static string ShownVersion { get { return PanelVersion + (only == null ? "" : only.Stamp); } }
    static bool Mine(string type, Func<string, Dictionary<string, object>, bool> f)
    {
        foreach (var b in only.List) foreach (var a in new[] { b, Hold(b) }) if (a != null && Json.Str(a, "tipo") == type && f(Json.Str(a, "valor"), a)) return true;
        return false;
    }
    static readonly Dictionary<string, string> Doors = new Dictionary<string, string> { { "enviar", "enviar" }, { "obs", "panelobs" }, { "revisar", "revisar" }, { "luz", "luz" }, { "intercom", "intercom" }, { "presentador", "presentador" }, { "mensaje", "mensaje" }, { "atem", "panelatem" }, { "control", "control" }, { "ventanas", "ventanas" } };

    static bool Allowed(Req r)
    {
        if (only == null) return true;
        var p = r.Path.Split('/'); string what = p.Length > 2 ? p[2] : "", which = p.Length > 3 ? p[3] : "", door; int n;
        if (what == "botones" || what == "estado") return true;
        if (what == "version") return r.Method == "GET";
        if (what == "pulsar" || what == "nivel" || what == "icono") return int.TryParse(which, out n) && only.Buttons.Contains(n);
        if (what == "volumen" || what == "silencio" || what == "mezcla") return only.Sound;
        if (what == "media" || what == "caratula" || what == "youtube") return only.Sound || Has("video");
        if (what == "ndi") return Has("visor") || Has("luz") || Has("puesto");
        if (Doors.TryGetValue(what, out door)) return Has(door);
        if (what == "util") return Tool.Shared(which) && (Has("puesto") || Has("intercom")) || only.List.Exists(b => { foreach (var a in new[] { b, Hold(b) }) if (a != null && Tool.Find(Json.Str(a, "tipo")) != null && Tool.Key(Json.Str(a, "tipo"), Json.Str(a, "valor")) == which) return true; return false; });
        if (what == "escaleta" || what == "rotulos" || what == "marcador") return Mine(what, (v, b) => Rundown.Key(b) == which);
        Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
        if (what == "contador") return Mine("contador", (v, b) => Counters.Key(v) == Json.Str(q, "clave"));
        if (what == "chat") return Mine("chat", (v, b) => v == Json.Str(q, "canal")) || (which == "pantalla" && Json.Str(q, "n") == "" && Has("chat"));
        if (what == "nota") return only.List.Exists(b => Notes.Shows(b, Json.Str(q, "titulo")));
        return false;
    }

    // Lo mismo para las conexiones continuas.
    static bool AllowedLive(string path, Dictionary<string, object> q)
    {
        if (only == null) return true;
        if (path == "/api/raton") return HasMouse();
        if (path == "/api/mando") return only.List.Exists(b => { foreach (var a in new[] { b, Hold(b) }) { object v; if (a != null && Json.Str(a, "tipo") == "mando" && a.TryGetValue("valor", out v) && Gamepad.Key(v) == Json.Str(q, "clave")) return true; } return false; });
        if (path == "/api/midi") return Has("midi");
        if (path == "/api/obs/sonido") return Has("panelobs");
        if (path == "/api/puesto") return Has("puesto");
        if (path == "/api/voz") return Has("intercom");
        if (path == "/api/ndi/vivo") return Json.Str(q, "programa") != "" ? Has("puesto") || Has("luz") : Json.Str(q, "pantalla") != "" ? Has("pantalla") : Has("visor") || Has("luz") || Has("puesto");
        return false;
    }
    const string NoRight = "Este teléfono no tiene permiso para eso. Se cambia en el editor de MiDeck, en Teléfonos y funciones.";

    static bool Has(string type)
    {
        foreach (var b in only != null ? only.List : Buttons())
            if (Json.Str(b, "tipo") == type || Json.Str(Hold(b), "tipo") == type) return true;
        return false;
    }
    static string IntercomSetup() { return Json.Str(Buttons().Find(b => Json.Str(b, "tipo") == "intercom") ?? Hold(Buttons().Find(b => Json.Str(Hold(b), "tipo") == "intercom")), "valor"); }
    static bool HasMouse() { return Has("raton") || Has("pantalla"); }

    static int ScreenNumber(string s)
    {
        int n;
        return int.TryParse(s, out n) && n > 0 && n <= 8 ? n : 1;
    }

    // Puesto de cámara. El teléfono manda: t a quién habla (0 todos, -4 dirección); c cámara; m nombre de quien la lleva; r respuesta; v número del mensaje visto; p sigo aquí.
    // El PC manda su estado como texto y la voz como sonido sin comprimir.
    static void AtPost(Stream s, Stream net, string key, string cam, string person, bool small)
    {
        if (!Has("puesto")) throw new DeckException("Añade antes un botón de puesto de cámara en el editor");
        var line = Crew.Join(key, cam, person); line.Small = small;
        OnLine(s, net, line, delegate { return Crew.State(line); });
    }
    static void OnLine(Stream s, Stream net, Crew.Line line, Func<string> state)
    {
        bool gone = false;
        new Thread(delegate()
        {
            try
            {
                while (true)
                {
                    int op; var d = ReadFrame(s, out op);
                    if (op == 8) break;
                    if (op == 2) { Crew.Talk(line, d); continue; }
                    string t = Encoding.UTF8.GetString(d);
                    if (op == 1 && t != "") Crew.Heard(line, t[0], t.Substring(1));
                }
            }
            catch (Exception) { }
            lock (line) { gone = true; Monitor.PulseAll(line); }
        }) { IsBackground = true }.Start();
        try
        {
            string sent = ""; var at = DateTime.MinValue; var clock = Stopwatch.StartNew(); long look = 0;
            while (true)
            {
                byte[][] sound;
                lock (line)
                {
                    if (line.Sound.Count == 0 && !gone) { int left = (int)(look - clock.ElapsedMilliseconds); if (left > 0) Monitor.Wait(line, left); }
                    if (gone) return;
                    sound = line.Sound.ToArray(); line.Sound.Clear();
                }
                foreach (var b in sound) SendFrame(net, 2, b);
                // El estado se mira ocho veces por segundo, no con cada trozo de voz.
                if (clock.ElapsedMilliseconds < look) continue;
                look = clock.ElapsedMilliseconds + 120;
                string now = state();
                if (now == sent && (DateTime.UtcNow - at).TotalMilliseconds < 1000) continue;
                SendFrame(net, 1, Encoding.UTF8.GetBytes(now)); sent = now; at = DateTime.UtcNow;
            }
        }
        catch (IOException) { }
        finally { Crew.Leave(line); }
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

    // Órdenes: m mover, w rueda, h rueda horizontal, z zoom, a ir a un punto, c clic (1 izquierdo, 2 derecho, 3 central, 4 atrás, 5 adelante),
    // d pulsar, u soltar, D y U lo mismo con el botón central, t texto, k tecla, p sigo aquí.
    static void Touch(Stream s)
    {
        if (!HasMouse()) throw new DeckException("Añade antes un botón de ratón táctil en el editor");
        var cfg = Config;
        bool held = false, middle = false;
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
                if (t[0] == 'm' || t[0] == 'w' || t[0] == 'h' || t[0] == 'z' || t[0] == 'c')
                {
                    var p = a.Split(',');
                    if (!int.TryParse(p[0], out x) || (p.Length > 1 && !int.TryParse(p[1], out y))) continue;
                    x = Math.Max(-2000, Math.Min(2000, x)); y = Math.Max(-2000, Math.Min(2000, y));
                }
                if (t[0] == 'a') PointAt(a.Split(','));
                else if (t[0] == 'c' && (x == 4 || x == 5)) mouse_event(0x80 | 0x100, 0, 0, x - 3, UIntPtr.Zero);
                else if (t[0] == 'm') mouse_event(1, x, y, 0, UIntPtr.Zero);
                else if (t[0] == 'w') mouse_event(0x800, 0, 0, x, UIntPtr.Zero);
                else if (t[0] == 'h') mouse_event(0x1000, 0, 0, x, UIntPtr.Zero);
                else if (t[0] == 'z') { int turn = Math.Max(-5, Math.Min(5, x)) * 120; if (turn != 0) Keys.WithCtrl(delegate { mouse_event(0x800, 0, 0, turn, UIntPtr.Zero); }); }
                else if (t[0] == 'c' && x == 3 && !middle) mouse_event(0x20 | 0x40, 0, 0, 0, UIntPtr.Zero);
                else if (t[0] == 'D' && !middle) { middle = true; mouse_event(0x20, 0, 0, 0, UIntPtr.Zero); }
                else if (t[0] == 'U' && middle) { middle = false; mouse_event(0x40, 0, 0, 0, UIntPtr.Zero); }
                else if (t[0] == 'c' && x == 1) mouse_event(2 | 4, 0, 0, 0, UIntPtr.Zero);
                else if (t[0] == 'c' && x == 2) mouse_event(8 | 16, 0, 0, 0, UIntPtr.Zero);
                else if (t[0] == 'd' && !held) { held = true; mouse_event(2, 0, 0, 0, UIntPtr.Zero); }
                else if (t[0] == 'u' && held) { held = false; mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
                else if (t[0] == 't') Keys.Type(a);
                else if (t[0] == 'k' && Array.IndexOf(TouchKeys, a) >= 0) Keys.Press(a);
            }
        }
        finally // si se corta, no deja ningún botón pulsado
        {
            if (held) mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            if (middle) mouse_event(0x40, 0, 0, 0, UIntPtr.Zero);
        }
    }

    static object PadOf(string key)
    {
        foreach (var b in Buttons())
            foreach (var a in new[] { b, Hold(b) })
            {
                object v;
                if (Json.Str(a, "tipo") == "mando" && a.TryGetValue("valor", out v) && Gamepad.Key(v) == key) return v;
            }
        return null;
    }

    static readonly List<string[]> Players = new List<string[]>(); // qué mando tiene abierto cada teléfono

    static void Play(Stream s, Stream net, string key, string phone)
    {
        var v = PadOf(key); var cfg = Config;
        if (v == null) throw new DeckException("Ese mando ha cambiado. Ciérralo y ábrelo otra vez.");
        var pad = new Gamepad(v); var me = new[] { key, phone }; bool shared; var gate = new object();
        Action<string> tell = m => { lock (gate) SendFrame(net, 1, Encoding.UTF8.GetBytes(m)); };
        lock (Players) { shared = !pad.Xbox && Players.Any(p => p[0] == key && p[1] != phone); Players.Add(me); }
        try
        {
            if (shared) tell("{\"aviso\":\"Otro teléfono usa este mismo mando. Para jugar dos, abre en cada uno un mando con teclas distintas.\"}");
            pad.Shake = n => { try { tell("{\"vibra\":" + n + "}"); } catch (IOException) { } catch (ObjectDisposedException) { } };
            while (true)
            {
                int op; string t = Encoding.UTF8.GetString(ReadFrame(s, out op));
                if (op == 8) return;
                if (cfg != Config) { cfg = Config; if (PadOf(key) == null) return; }
                if (op != 1) continue;
                long mark; // el teléfono mide cuánto tarda en ir y volver
                if (t.StartsWith("e") && long.TryParse(t.Substring(1), out mark)) tell("{\"eco\":" + mark + "}");
                else pad.Take(t);
            }
        }
        finally { lock (Players) Players.Remove(me); pad.End(); } // si se corta, no deja ninguna tecla pulsada
    }

    static void SendFrame(Stream net, int op, byte[] d)
    {
        object en; if (op == 1 && EnglishLive.TryGetValue(net, out en)) d = Encoding.UTF8.GetBytes(Lang.Answer((string)en, Encoding.UTF8.GetString(d)));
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

    // PIN correcto y teléfono autorizado. Desde el propio PC basta el PIN. Devuelve la huella del teléfono.
    static string Enter(Req r, ref int code)
    {
        CheckPin(r.Pin, r.Ip, ref code);
#if !PRUEBA
        if (r.Local) return "";
#endif
        code = 403;
        string id = Phones.Check(r.Phone, r.Ip, r.Agent, r.Role);
        code = 200;
        return id;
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

    static bool IsPicture(Dictionary<string, object> b) { string i = Json.Str(b, "icono"); return i.StartsWith("img:") || i.StartsWith("prog:"); }

    // Icono de un botón que no es un dibujo: imagen propia, icono de un programa elegido o el del que abre.
    static string Picture(Dictionary<string, object> b)
    {
        string i = Json.Str(b, "icono");
        if (i.StartsWith("img:")) return Images.Get(i.Substring(4));
        if (i.StartsWith("prog:")) return Icons.Get(i.Substring(5));
        return i == "auto" && Json.Str(b, "tipo") == "abrir" ? Icons.Get(Json.Str(b, "valor")) : "";
    }

    static string Route(Req r, ref string type, ref int code)
    {
        string method = r.Method, path = r.Path; only = null;
        if (method == "GET" && path == "/iconos.js")
        {
            type = "application/javascript";
            return File.ReadAllText(Path.Combine(Dir, "iconos.js"), Encoding.UTF8);
        }
        if (method == "GET" && path == "/manifest.webmanifest") { type = "application/manifest+json"; return HomeIcon.Manifest; }
        if (path == "/editor" || path.StartsWith("/api/editor/")) return Editor(r, ref type, ref code);
        if (method == "GET" && path == "/")
        {
            type = "text/html";
            return File.ReadAllText(Path.Combine(Dir, "index.html"), Encoding.UTF8);
        }
        if (method == "GET" && Graphic.Mine(path, r.Local && (r.Host == "127.0.0.1:" + port || r.Host == "localhost:" + port)))
        {
            if (path.EndsWith("/estado")) return Json.Write(Graphic.State());
            if (path.Contains("/logo/")) return Json.Write(new Dictionary<string, object> { { "png", Images.Get(path.Substring(path.LastIndexOf('/') + 1)) } });
            if (path.EndsWith("/logo")) return Json.Write(new Dictionary<string, object> { { "png", Graphic.LogoPicture() } });
            type = "text/html"; return Graphic.Page;
        }
        if (path.StartsWith("/p/")) return Questions.Route(method, path, r.Body, r.Ip, ref type, ref code);
        if (!path.StartsWith("/api/")) { code = 404; throw new DeckException("No encontrado"); }
        string who = Enter(r, ref code);
        only = RightsOf(who); if (!Allowed(r)) throw new DeckException(NoRight);

        if (method == "POST" && path.StartsWith("/api/enviar/"))
        {
            if (!Has("enviar")) throw new DeckException("Añade antes un botón de pasar textos y fotos en el editor");
            if (path == "/api/enviar/texto")
            {
                Dictionary<string, object> q;
                try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
                if (q == null) throw new DeckException("El texto es demasiado largo");
                string text = Json.Str(q, "texto");
                Clip.Set(text);
                Window.Do(delegate { ShareForm.Message(text); });
                return "{\"ok\":true}";
            }
            if (path == "/api/enviar/traer") return Json.Write(new Dictionary<string, object> { { "texto", Clip.Get() } });
            if (path == "/api/enviar/permiso") return Share.Ask(who) ? "{\"ok\":true}" : "{\"espera\":true}";
            if (path == "/api/enviar/foto")
            {
                if (!Share.May(who)) throw new DeckException("El PC todavía no permite guardar fotos de este teléfono");
                Share.Photo(r.Input, ref r.Left);
                return "{\"ok\":true}";
            }
        }
        if (path.StartsWith("/api/util/"))
        {
            Dictionary<string, object> q = null;
            if (method != "GET") { try { q = Json.Parse(r.Body); } catch (Exception) { } if (q == null) throw new DeckException("Los datos no son válidos"); }
            return Json.Write(Tool.State(path.Substring(10), who == "" ? r.Phone : who, q));
        }
        if (method == "GET" && path == "/api/botones")
        {
            LoadConfig(); // así basta con recargar la página tras editar config.json
            var pages = new List<object>();
            int id = 0;
            string shown = ShownVersion; // antes que las páginas: si cambian entre medias, el teléfono las pide otra vez
            var all = Pages();
            for (int at = 0; at < all.Count; at++)
            {
                var p = all[at]; var res = new List<object>();
                if (only != null && !only.Pages.Contains(at)) { id += Items(p, "botones").Count; continue; }
                foreach (var b in Items(p, "botones"))
                {
                    var hold = Hold(b);
                    res.Add(new Dictionary<string, object> {
                        {"largo",Json.Str(b,"tipo")=="contador" ? "" : Json.Str(b,"tipo")=="inicio" && hold == null ? "Añadir un minuto" : hold == null ? null : Json.Str(hold,"texto")},
                        {"id",id++},{"texto",Json.Str(b,"texto")},{"icono",IsPicture(b)?"auto":Json.Str(b,"icono")},{"lleno",Json.Str(b,"lleno")=="True"&&Json.Str(b,"icono").StartsWith("img:")},{"color",Json.Str(b,"color")},
                        {"carpeta",Place(Folder(all,b))},{"obs",Json.Str(b,"tipo")=="obs"},{"atem",Json.Str(b,"tipo")=="atem"},{"nivel",Json.Str(b,"tipo")=="nivel"},{"info",Json.Str(b,"tipo")=="info"||Json.Str(b,"tipo")=="contador"},{"energia",Json.Str(b,"tipo")=="energia"},{"confirmar",Json.Str(b,"confirmar")=="True"||(Json.Str(b,"tipo")=="energia"&&(Json.Str(b,"valor")=="apagar"||Json.Str(b,"valor")=="reiniciar"))} });
                }
                pages.Add(new Dictionary<string, object> { { "nombre", Json.Str(p, "nombre") }, { "padre", Json.Str(p, "carpeta") == "" ? -1 : Math.Max(0, Place(only == null ? Parent(all, at) : ParentOf(all, at))) }, { "botones", res } });
            }
            if (pages.Count == 0) pages.Add(new Dictionary<string, object> { { "nombre", "Sin páginas" }, { "padre", -1 }, { "botones", new List<object>() } }); // sus páginas ya no existen
            return Json.Write(new Dictionary<string, object> { { "paginas", pages }, { "version", shown }, { "limitado", only != null }, { "funcion", only != null && only.Role != null ? only.Role.Id : "" }, { "abrir", only != null && only.Role != null ? only.Role.Opens : "" }, { "sonido", only == null || only.Sound }, { "reposo", RestMinutes() }, { "reposoVisor", only == null || Has("visor") ? RestSignal() : null }, { "tema", Json.Str(Config, "tema") }, { "marca", Brand.ForPhone() } });
        }
        if (method == "GET" && path == "/api/version") return Json.Write(Updates.State());
        if (method == "POST" && (path == "/api/version/buscar" || path == "/api/version/instalar"))
        {
            Updates.Remote(path == "/api/version/instalar");
            return Json.Write(Updates.State());
        }
        // Todos los teléfonos con los mismos permisos ven lo mismo: la respuesta sirve un cuarto de segundo, o hasta que alguien pulse algo.
        if (method == "GET" && path == "/api/estado") lock (panels)
        {
            string shown = ShownVersion; int turn = Thread.VolatileRead(ref moves); Panel kept; var at = DateTime.UtcNow;
            if (panels.TryGetValue(shown, out kept) && kept.Turn == turn && at >= kept.At && (at - kept.At).TotalMilliseconds < 250) return kept.Text;
            if (panels.Count > 40) panels.Clear();
            string text = PanelState(); panels[shown] = new Panel { Text = text, At = at, Turn = turn }; return text;
        }

        int n;
        if (method == "GET" && path == "/api/caratula") return Json.Write(Media.Cover());
        if (method == "GET" && path == "/api/media") return Json.Write(Media.Panel());
        if (method == "POST" && path == "/api/media/orden")
        {
            Dictionary<string, object> q;
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            string what = Json.Str(q, "que"), val = Json.Str(q, "valor");
            if (what == "fuente") Media.Choose(val);
            else if (what == "tramo") Media.Part(val);
            else if (what == "youtube") Tube.Do(val);
            else
            {
                if (!int.TryParse(val, out n)) throw new DeckException("Falta el tiempo");
                if (what == "mover") Media.Seek(n);
                else if (what == "saltar") Media.Jump(n);
                else if (what == "parar") Media.StopIn(n);
                else throw new DeckException("Orden desconocida");
            }
            return Json.Write(Media.Panel());
        }
        if (method == "GET" && path == "/api/youtube") return TubeList.State();
        if (method == "POST" && path == "/api/youtube/lista")
        {
            Dictionary<string, object> q;
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            return TubeList.Do(Json.Str(q, "que"), Json.Obj(q, "video"));
        }
        if (method == "POST" && (path == "/api/youtube/buscar" || path == "/api/youtube/abrir" || path == "/api/youtube/ver"))
        {
            Dictionary<string, object> q;
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            string v = Json.Str(q, "valor");
            if (path == "/api/youtube/buscar") return Json.Write(TubeSearch.Find(v));
            if (path == "/api/youtube/abrir") TubeSearch.Open(v); else TubeSearch.See(v);
            return "{\"ok\":true}";
        }
        if (method == "POST" && (path == "/api/media/alternar" || path == "/api/media/siguiente" || path == "/api/media/anterior"))
        {
            Media.Do(path.Substring(11));
            return "{\"ok\":true}";
        }
        if (path == "/api/obs" || path.StartsWith("/api/obs/"))
        {
            if (!Has("panelobs")) throw new DeckException("Añade antes un botón de panel de OBS en el editor");
            if (method == "GET" && path == "/api/obs") return Json.Write(Obs.Panel());
            string what = path.Length > 9 ? path.Substring(9) : "";
            if (method == "POST" && Array.IndexOf(new[] { "directo", "grabar", "escena", "volumen", "silencio", "pausa", "guardar", "repeticion", "camara", "estudio", "previa", "pasar", "transicion", "duracion", "elemento", "imagen", "texto", "video", "captura" }, what) >= 0)
            {
                Dictionary<string, object> q;
                try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
                int.TryParse(Json.Str(q, "valor"), out n);
                if (what == "imagen") return Json.Write(new Dictionary<string, object> { { "imagen", Obs.Picture(Json.Str(q, "nombre"), n) } });
                if (what == "captura") return Json.Write(new Dictionary<string, object> { { "archivo", Obs.Capture() } });
                if (what == "texto") { Obs.SetText(Json.Str(q, "nombre"), Json.Str(q, "texto")); return "{\"ok\":true}"; }
                if (what == "video") { Obs.Video(Json.Str(q, "nombre"), n); return "{\"ok\":true}"; }
                int id;
                int.TryParse(Json.Str(q, "id"), out id);
                Obs.Set(what, Json.Str(q, "nombre"), n, id);
                return "{\"ok\":true}";
            }
        }
        if (method == "POST" && path == "/api/contador")
        {
            Dictionary<string, object> q;
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            return Json.Write(new Dictionary<string, object> { { "n", Counters.Change(Json.Str(q, "clave"), Json.Str(q, "accion")) } });
        }
        if (method == "POST" && path == "/api/chat/pantalla")
        {
            Dictionary<string, object> q; int which;
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            if (!int.TryParse(Json.Str(q, "n"), out which)) { Graphic.Quiet(); return "{\"ok\":true}"; }
            return Json.Write(new Dictionary<string, object> { { "mensaje", Chat.Show(Json.Str(q, "canal"), which) } });
        }
        if (method == "POST" && path == "/api/chat")
        {
            Dictionary<string, object> q; int from; long stamp;
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            int.TryParse(Json.Str(q, "desde"), out from); long.TryParse(Json.Str(q, "marca"), out stamp);
            return Json.Write(Chat.Read(Json.Str(q, "canal"), from, stamp));
        }
        if (method == "POST" && (path == "/api/nota" || path == "/api/nota/marcar"))
        {
            Dictionary<string, object> q;
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            return Json.Write(Notes.Get(q, path == "/api/nota/marcar"));
        }
        if (method == "POST" && path.StartsWith("/api/nivel/") && int.TryParse(path.Substring(11), out n))
        {
            var list = Buttons(); Dictionary<string, object> q; int to;
            if (r.Version != "" && r.Version != ShownVersion) { code = 409; throw new DeckException("El panel acaba de cambiar"); }
            try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            if (n < 0 || n >= list.Count || Json.Str(list[n], "tipo") != "nivel" || !int.TryParse(Json.Str(q, "valor"), out to)) throw new DeckException("Ese deslizador ya no existe. Recarga la página.");
            Level.Set(Json.Str(list[n], "valor"), to);
            return "{\"ok\":true}";
        }
        if (path == "/api/revisar")
        {
            if (!Has("revisar")) throw new DeckException("Añade antes un botón de comprobación en el editor");
            if (method == "GET") return Json.Write(Review.Get());
            if (method == "POST")
            {
                Dictionary<string, object> q;
                try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
                string what = Json.Str(q, "que");
                if (what != "directo" && what != "grabar") throw new DeckException("Orden desconocida");
                Obs.Set(what, "", 1, 0);
                return "{\"ok\":true}";
            }
        }
        if (method == "GET" && path == "/api/luz")
        {
            if (!Has("luz")) throw new DeckException("Añade antes un botón de luz de cámara en el editor");
            Stage.Lamp();
            var lights = Atem.Lights(); Obs.Lights(lights);
            return Json.Write(lights);
        }
        if (path == "/api/intercom" || path.StartsWith("/api/intercom/"))
        {
            if (!Has("intercom")) throw new DeckException("Añade antes un botón de intercom en el editor");
            if (method == "GET") return Json.Write(Crew.Board(IntercomSetup()));
            Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
            int to; int.TryParse(Json.Str(q, "a"), out to);
            if (path == "/api/intercom/voz")
            {
                long at; long.TryParse(Json.Str(q, "t"), out at);
                Voice.Hold(r.Phone, at, Json.Str(q, "on") == "True", to, IntercomSetup().Split('\n')[0]);
                return "{\"ok\":true}";
            }
            if (path == "/api/intercom/mensaje") { Crew.Tell(to, Json.Str(q, "texto")); return "{\"ok\":true}"; }
            if (path == "/api/intercom/cuenta")
            {
                int secs; if (!int.TryParse(Json.Str(q, "segundos"), out secs) || secs < 0 || secs > 60) throw new DeckException("La cuenta atrás va de 1 a 60 segundos");
                Crew.Count(to, secs); return "{\"ok\":true}";
            }
            if (path == "/api/intercom/llamar") { Crew.Call(to); return "{\"ok\":true}"; }
            if (path == "/api/intercom/callar") { Crew.Shut(to); return "{\"ok\":true}"; }
            if (path == "/api/intercom/atender") { Crew.Attend(to); return "{\"ok\":true}"; }
        }
        if (path == "/api/presentador" || path == "/api/presentador/visto")
        {
            if (!Has("presentador")) throw new DeckException("Añade antes un botón de pantalla del presentador en el editor");
            if (method == "GET") return Json.Write(Stage.Screen());
            if (method == "POST") { int which; try { int.TryParse(Json.Str(Json.Parse(r.Body), "n"), out which); } catch (Exception) { which = 0; } Stage.Seen(which); return "{\"ok\":true}"; }
        }
        if (path.StartsWith("/api/escaleta/"))
        {
            if (!Has("escaleta")) throw new DeckException("Añade antes un botón de escaleta en el editor");
            string which = path.Substring(14);
            if (method == "POST")
            {
                Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
                string what = Json.Str(q, "que"); int from, to; if (!int.TryParse(Json.Str(q, "desde"), out from)) from = -1; if (!int.TryParse(Json.Str(q, "a"), out to)) to = -1;
                if (Array.IndexOf(new[] { "empezar", "ensayar", "siguiente", "ir", "terminar" }, what) < 0) throw new DeckException("Orden desconocida");
                Rundown.Do(which, what, from, to);
            }
            return Json.Write(Rundown.State(which));
        }
        if (path.StartsWith("/api/marcador/"))
        {
            string which = path.Substring(14);
            if (method == "POST") { Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { throw new DeckException("No se entiende el marcador"); } Score.Do(which, q); }
            return Json.Write(Score.State(which));
        }
        if (path.StartsWith("/api/rotulos/"))
        {
            if (!Has("rotulos")) throw new DeckException("Añade antes un botón de rótulos en el editor");
            string which = path.Substring(13);
            if (method == "POST") { Dictionary<string, object> q; try { q = Json.Parse(r.Body); } catch (Exception) { throw new DeckException("No se entiende el rótulo"); } Graphic.Do(which, q); }
            return Json.Write(Graphic.List(which));
        }
        if (path == "/api/mensaje")
        {
            if (!Has("mensaje")) throw new DeckException("Añade antes un botón de mensaje al presentador en el editor");
            if (method == "GET") return Json.Write(Stage.Sent());
            if (method == "POST") { string words; try { words = Json.Str(Json.Parse(r.Body), "texto"); } catch (Exception) { throw new DeckException("No se entiende el mensaje"); } Stage.Check(words); return Json.Write(new Dictionary<string, object> { { "mensaje", Stage.Send(words) } }); }
        }
        if (path == "/api/atem")
        {
            if (!Has("panelatem")) throw new DeckException("Añade antes un botón de panel del ATEM en el editor");
            if (method == "GET") return Json.Write(Atem.Panel());
            if (method == "POST")
            {
                Dictionary<string, object> q;
                try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
                if (Json.Str(q, "que") == "buscar") { Atem.Hurry(); return "{\"ok\":true}"; }
                Atem.Do(Json.Str(q, "que"));
                return "{\"ok\":true}";
            }
        }
        if (path == "/api/control")
        {
            if (!Has("control")) throw new DeckException("Añade antes un botón de control del PC en el editor");
            if (method == "GET") return Json.Write(new Dictionary<string, object> { { "salidas", Endpoints.List(false) }, { "micros", Endpoints.List(true) }, { "brillo", Bright.List() }, { "programas", Tasks.List() } });
            if (method == "POST")
            {
                Dictionary<string, object> q;
                try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
                string what = Json.Str(q, "que"), id = Json.Str(q, "id"); int which, level;
                if (what == "icono") return Json.Write(new Dictionary<string, object> { { "png", Tasks.Icon(id) } });
                if (what == "sonido") Endpoints.Use(id);
                else if (what == "cerrar") Tasks.Kill(id);
                else if (what == "brillo" && int.TryParse(id, out which) && which > 0 && int.TryParse(Json.Str(q, "nivel"), out level)) Bright.Set(which, level);
                else throw new DeckException("Orden desconocida");
                return "{\"ok\":true}";
            }
        }
        if (path == "/api/ventanas" || path.StartsWith("/api/ventanas/"))
        {
            if (!Has("ventanas")) throw new DeckException("Añade antes un botón de ventanas abiertas en el editor");
            if (method == "GET" && path == "/api/ventanas") return Json.Write(Wins.List());
            string what = path.Length > 14 ? path.Substring(14) : "";
            if (method == "POST" && Array.IndexOf(new[] { "ir", "minimizar", "cerrar", "icono" }, what) >= 0)
            {
                Dictionary<string, object> q;
                try { q = Json.Parse(r.Body); } catch (Exception) { q = null; }
                if (what == "icono") return Json.Write(new Dictionary<string, object> { { "png", Wins.Icon(Json.Str(q, "id")) } });
                Wins.Do(what, Json.Str(q, "id"));
                return "{\"ok\":true}";
            }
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
            var list = Buttons();
            if (r.Version != "" && r.Version != ShownVersion) { code = 409; throw new DeckException("El panel acaba de cambiar"); }
            if (n < 0 || n >= list.Count) throw new DeckException("Ese botón ya no existe. Recarga la página.");
            // Mantener pulsado un contador abre sus opciones: restar y poner a cero.
            if (held && Json.Str(list[n], "tipo") == "contador") return Json.Write(Counters.Open(Json.Str(list[n], "texto"), Json.Str(list[n], "valor")));
            if (held && Json.Str(list[n], "tipo") == "inicio" && Hold(list[n]) == null) return Json.Write(new Dictionary<string, object> { { "pronto", true }, { "mensaje", Graphic.More(Json.Str(list[n], "valor")) } });
            var act = held ? Hold(list[n]) : list[n];
            if (!held && (only == null || only.Role == null)) Favs.Used(list[n]);
            if (act == null) throw new DeckException("Ese botón no tiene segunda función. Recarga la página.");
            object v;
            act.TryGetValue("valor", out v);
            var tool = Tool.Find(Json.Str(act, "tipo"));
            if (tool != null)
            {
                string told = tool.Press(Json.Str(act, "valor"));
                return Json.Write(told == null ? new Dictionary<string, object> { { "util", Tool.Key(Json.Str(act, "tipo"), Json.Str(act, "valor")) }, { "titulo", Json.Str(act, "texto") } } : new Dictionary<string, object> { { "pronto", true }, { "mensaje", told } });
            }
            if (Json.Str(act, "tipo") == "tiempo") { Timers.Toggle(Json.Str(act, "texto"), v as string); return "{\"ok\":true}"; }
            if (Json.Str(act, "tipo") == "pantalla") return Json.Write(new Dictionary<string, object> { { "pantalla", ScreenNumber(v as string) } });
            if (Json.Str(act, "tipo") == "midi") return Json.Write(new Dictionary<string, object> { { "midi", v as string ?? "" } });
            if (Json.Str(act, "tipo") == "info") return Json.Write(new Dictionary<string, object> { { "mensaje", Info.Get(v as string ?? "").Detail } });
            if (Json.Str(act, "tipo") == "panelobs") return "{\"panelobs\":true}";
            if (Json.Str(act, "tipo") == "macro") return Json.Write(new Dictionary<string, object> { { "ok", true }, { "pronto", true }, { "mensaje", Macros.Press(v, Json.Str(act, "texto")) } });
            if (Json.Str(act, "tipo") == "revisar") return "{\"revisar\":true}";
            if (Json.Str(act, "tipo") == "nivel") { Level.Toggle(Json.Str(act, "valor")); return "{\"pronto\":true}"; }
            if (Json.Str(act, "tipo") == "panelatem") return "{\"panelatem\":true}";
            if (Json.Str(act, "tipo") == "luz") return "{\"luz\":true}";
            if (Json.Str(act, "tipo") == "video")
            {
                string how = Json.Str(act, "valor");
                if (how == "" || how == "buscar" || how == "lista" || how == "favoritos") return "{\"video\":true,\"ver\":\"" + how + "\"}";
                return Json.Write(new Dictionary<string, object> { { "pronto", true }, { "mensaje", Player.Do(how) } });
            }
            if (Json.Str(act, "tipo") == "presentador") return "{\"presentador\":true}";
            if (Json.Str(act, "tipo") == "puesto") return "{\"puesto\":true}";
            if (Json.Str(act, "tipo") == "intercom") return "{\"intercom\":true}";
            if (Json.Str(act, "tipo") == "escaleta") return Json.Write(new Dictionary<string, object> { { "escaleta", Rundown.Key(act) }, { "titulo", Json.Str(act, "texto") } });
            if (Json.Str(act, "tipo") == "marcador") return Json.Write(new Dictionary<string, object> { { "marcador", Rundown.Key(act) }, { "titulo", Json.Str(act, "texto") } });
            if (Json.Str(act, "tipo") == "rotulos") return Json.Write(Graphic.Press(act));
            if (Json.Str(act, "tipo") == "logo") return Json.Write(new Dictionary<string, object> { { "pronto", true }, { "mensaje", Graphic.SetLogo(Json.Str(act, "valor")) } });
            if (Json.Str(act, "tipo") == "inicio") return Json.Write(new Dictionary<string, object> { { "pronto", true }, { "mensaje", Graphic.Toggle(Json.Str(act, "valor")) } });
            if (Json.Str(act, "tipo") == "realizacion") return Json.Write(new Dictionary<string, object> { { "pronto", true }, { "mensaje", Director.Toggle(Json.Str(act, "valor")) } });
            if (Json.Str(act, "tipo") == "mensaje")
            {
                if (Json.Str(act, "valor").Trim() == "") return "{\"escribir\":true}";
                return Json.Write(new Dictionary<string, object> { { "pronto", true }, { "mensaje", Stage.Toggle(Json.Str(act, "valor")) } });
            }
            if (Json.Str(act, "tipo") == "momento") return Json.Write(new Dictionary<string, object> { { "mensaje", Moments.Add(v as string ?? "") } });
            if (Json.Str(act, "tipo") == "chat") return Json.Write(new Dictionary<string, object> { { "chat", v as string ?? "" } });
            if (Json.Str(act, "tipo") == "atem") { Atem.Do(Json.Str(act, "valor")); return "{\"pronto\":true}"; }
            if (Json.Str(act, "tipo") == "obs" && Json.Str(act, "valor") == "captura") return Json.Write(new Dictionary<string, object> { { "mensaje", "Guardada: " + Obs.Capture() } });
            if (Json.Str(act, "tipo") == "control") return "{\"control\":true}";
            if (Json.Str(act, "tipo") == "ventanas") return "{\"ventanas\":true}";
            if (Json.Str(act, "tipo") == "contador")
            {
                int sum = Counters.Add(v as string ?? "");
                return Json.Write(held ? new Dictionary<string, object> { { "mensaje", Json.Str(act, "texto") + ": " + sum } } : new Dictionary<string, object> { { "cuenta", sum }, { "id", n } });
            }
            if (Json.Str(act, "tipo") == "nota") return Json.Write(Notes.Open(n, held));
            if (Json.Str(act, "tipo") == "enviar") return "{\"enviar\":true}";
            if (Json.Str(act, "tipo") == "carpeta") return Json.Write(new Dictionary<string, object> { { "carpeta", Place(Folder(Pages(), act)) } });
            if (Json.Str(act, "tipo") == "energia") return Json.Write(new Dictionary<string, object> { { "mensaje", Power.Toggle(v as string ?? "") } });
            if (Json.Str(act, "tipo") == "mando") return Json.Write(Gamepad.Open(act));
            if (Json.Str(act, "tipo") == "raton") return "{\"raton\":true}";
            if (Json.Str(act, "tipo") == "visor") return Json.Write(new Dictionary<string, object> { { "visor", v as string ?? "" } });
            Run(Json.Str(act, "tipo"), v);
            return "{\"ok\":true}";
        }
        if (method == "GET" && path.StartsWith("/api/icono/") && int.TryParse(path.Substring(11), out n))
        {
            var list = Buttons();
            return Json.Write(new Dictionary<string, object> { { "png", n >= 0 && n < list.Count ? Picture(list[n]) : "" } });
        }
        code = 404;
        throw new DeckException("No encontrado");
    }
}

// Lo que las herramientas recuerdan aunque se reinicie el PC: listas marcadas, tiempos de los patrocinadores y mensajes.
static class Store
{
    static readonly string FileName = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "herramientas.json");
    static readonly object gate = new object(); static Dictionary<string, object> all;
    static void Load()
    {
        if (all != null) return;
        try { all = File.Exists(FileName) ? Json.Parse(File.ReadAllText(FileName, Encoding.UTF8)) : null; } catch (Exception) { Program.Log("herramientas.json no se puede leer: se empieza de cero."); }
        if (all == null) all = new Dictionary<string, object>();
    }
    public static Dictionary<string, object> Get(string key) { lock (gate) { Load(); var d = Json.Obj(all, key); return d == null ? new Dictionary<string, object>() : new Dictionary<string, object>(d); } }
    public static void Set(string key, Dictionary<string, object> value)
    {
        lock (gate)
        {
            Load(); if (value == null || value.Count == 0) all.Remove(key); else all[key] = value;
            try
            {
                string tmp = FileName + ".tmp"; File.WriteAllText(tmp, Json.Write(all), new UTF8Encoding(false));
                if (File.Exists(FileName)) File.Replace(tmp, FileName, null); else File.Move(tmp, FileName);
            }
            catch (Exception e) { Program.Log("No se pudo guardar herramientas.json: " + e.Message); }
        }
    }
}

// Herramientas del teléfono. Cada una dice qué filas se ven y qué hace cada orden; el teléfono las dibuja todas con el mismo panel.
abstract class Tool
{
    static readonly Dictionary<string, Tool> all = new Dictionary<string, Tool> {
        { "repite", new Replay() }, { "votacion", new Poll() }, { "sorteo", new Raffle() }, { "preguntas", new Questions() }, { "cinta", new Ticker() }, { "patrocinadores", new Sponsors() },
        { "ajustecamara", new CameraTool() }, { "croma", new ChromaTool() }, { "fotosatem", new StillsTool() }, { "ptz", new Ptz() },
        { "mensajes", new TeamChat() }, { "listaequipo", new CheckTool() }, { "planos", new Shots() }, { "grabaintercom", new Tape() },
        { "retardo", new Delays() }, { "bajamusica", new Duck() }, { "perfil", new Profiles() }, { "buscador", new Finder() } };
    public static Tool Find(string type) { Tool t; return all.TryGetValue(type, out t) ? t : null; }

    public abstract string Name { get; }
    public virtual void Check(string v) { }
    public virtual List<object> View(string v, string who) { return new List<object>(); }
    public virtual string Do(string v, Dictionary<string, object> q, string who) { throw new DeckException("Orden desconocida"); }
    public virtual bool On(string v) { return false; }
    // Lo que pasa al tocar el botón. null: se abre su panel.
    public virtual string Press(string v) { return null; }
    // true: también vale en macros y acciones automáticas.
    public virtual bool Quick { get { return false; } }
    protected virtual int Every { get { return 1000; } }

    public static string Key(string type, string v) { return Program.Hash(type + "\n" + v); }
    // Los puestos y el intercom abren los mensajes del equipo aunque no haya un botón para ellos.
    static readonly string Team = Key("mensajes", "");
    public static bool Shared(string key) { return key == Team || key == "mensajes"; }
    static Tool Of(string key, out string v, out string title)
    {
        foreach (var b in Program.Buttons()) foreach (var x in new[] { b, Program.Hold(b) })
        {
            var t = x == null ? null : Find(Json.Str(x, "tipo")); if (t == null) continue;
            v = Json.Str(x, "valor"); if (Key(Json.Str(x, "tipo"), v) == key) { title = Json.Str(x, "texto"); return t; }
        }
        v = title = ""; if (Shared(key)) return Find("mensajes");
        throw new DeckException("Ese botón ha cambiado en el PC. Ciérralo y ábrelo otra vez");
    }
    public static Dictionary<string, object> State(string key, string who, Dictionary<string, object> order)
    {
        string v, title, said = null; var t = Of(key, out v, out title);
        if (order != null) said = t.Do(v, order, who);
        var d = new Dictionary<string, object> { { "titulo", title.Trim() == "" ? t.Name : title }, { "filas", t.View(v, who) }, { "cada", t.Every } };
        if (said != null) d["mensaje"] = said; return d;
    }
    // Lo que añaden a los gráficos de OBS.
    public static void Paint(Dictionary<string, object> d) { Poll.Paint(d); Raffle.Paint(d); Questions.Paint(d); Ticker.Paint(d); Sponsors.Paint(d); }

    // Filas.
    static Dictionary<string, object> D(object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
    protected static object Text(string v, string look) { return D(new object[] { "t", "p", "v", v, "c", look }); }
    protected static object Head(string v) { return D(new object[] { "t", "h", "v", v }); }
    // look: "si" encendido, "va" principal, "no" peligro, "seguro" pide un segundo toque, "off" no se puede tocar.
    protected static object Btn(string v, string look, params object[] q) { return D(new object[] { "v", v, "c", look, "q", D(q) }); }
    protected static object Row(params object[] b) { return D(new object[] { "t", "b", "b", b }); }
    protected static object Item(string v, string small, string look, params object[] b) { return D(new object[] { "t", "f", "v", v, "s", small, "c", look, "b", b }); }
    protected static object Field(string id, string label, string value, int max, string button, params object[] q) { return D(new object[] { "t", "i", "k", id, "v", label, "x", value, "max", max, "btn", button, "q", D(q) }); }
    protected static object Range(string id, string label, double value, double min, double max, double step, string unit, params object[] q) { return D(new object[] { "t", "r", "k", id, "v", label, "n", value, "min", min, "max", max, "paso", step, "u", unit, "q", D(q) }); }
    protected static object Bar(string v, int pct, string small) { return D(new object[] { "t", "m", "v", v, "n", pct, "s", small }); }
    protected static object Picture(string src) { return D(new object[] { "t", "g", "src", src }); }
    protected static object Pad() { return D(new object[] { "t", "d" }); }

    protected static string Q(Dictionary<string, object> q, string k) { return Json.Str(q, k); }
    protected static int N(Dictionary<string, object> q, string k) { int n; return int.TryParse(Json.Str(q, k), out n) ? n : -1; }
    protected static double F(Dictionary<string, object> q, string k)
    {
        object v; if (q == null || !q.TryGetValue(k, out v) || v == null || v is string || v is bool) throw new DeckException("Falta el valor");
        try { return Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture); } catch (Exception) { throw new DeckException("Ese valor no es un número"); }
    }
    protected static string One(string v, int max) { v = v.Replace("\r", " ").Replace("\n", " ").Trim(); return v.Length > max ? v.Substring(0, char.IsHighSurrogate(v[max - 1]) ? max - 1 : max) : v; }
    protected static string Ago(double secs) { int s = (int)Math.Max(0, secs); return s >= 3600 ? s / 3600 + " h " + s % 3600 / 60 + " min" : s >= 60 ? s / 60 + " min " + s % 60 + " s" : s + " s"; }
    protected static object Seen() { return Graphic.Seen ? null : Text("OBS no está mostrando los gráficos de MiDeck. Añádelos desde el editor, en este mismo botón.", "ojo"); }
    protected static int Dice(int n) { using (var r = RandomNumberGenerator.Create()) { var b = new byte[4]; uint x, top = uint.MaxValue - uint.MaxValue % (uint)n; do { r.GetBytes(b); x = BitConverter.ToUInt32(b, 0); } while (x >= top); return (int)(x % (uint)n); } }
}

// 1. Repetición: guarda el búfer de OBS, lo pone al aire a cámara lenta y vuelve sola. Valor: "segundos:velocidad".
class Replay : Tool
{
    const string Scene = "MiDeck repetición", Video = "MiDeck repetición vídeo";
    static readonly object gate = new object(); static int turn; static bool on; static string back = "";
    public override string Name { get { return "Repetición"; } }
    public override bool Quick { get { return true; } }
    static void Read(string v, out int secs, out int speed)
    {
        var p = v.Split(':'); secs = speed = 0;
        if (p.Length != 2 || !int.TryParse(p[0], out secs) || !int.TryParse(p[1], out speed) || secs < 2 || secs > 60 || speed < 20 || speed > 100) throw new DeckException("la repetición puede durar de 2 a 60 segundos, a una velocidad del 20 al 100 %");
    }
    public override void Check(string v) { int a, b; Read(v, out a, out b); }
    public override bool On(string v) { lock (gate) return on; }

    public override string Press(string v)
    {
        int secs, speed; Read(v, out secs, out speed); int me; bool stop;
        lock (gate) { stop = on; me = ++turn; on = !stop; }
        if (stop) { Return(); return "Repetición terminada"; }
        try
        {
            var obs = Program.Obs;
            if (Json.Str(obs.Call("GetReplayBufferStatus", true), "outputActive") != "True") throw new DeckException("El búfer de repetición de OBS está parado. Actívalo en OBS, en Ajustes → Salida → Búfer de repetición, y pulsa «Iniciar búfer de repetición»");
            string scene = Json.Str(obs.Call("GetCurrentProgramScene", false), "currentProgramSceneName");
            if (scene != Scene) lock (gate) back = scene;
            string old = Json.Str(obs.Call("GetLastReplayBufferReplay", true), "savedReplayPath");
            obs.Call("SaveReplayBuffer", false);
            new Thread(delegate() { Run(me, old, secs, speed); }) { IsBackground = true }.Start();
        }
        catch (DeckException) { lock (gate) if (turn == me) on = false; throw; }
        return "Preparando la repetición…";
    }
    static bool Mine(int me) { lock (gate) return on && turn == me; }
    static void Run(int me, string old, int secs, int speed)
    {
        var obs = Program.Obs;
        try
        {
            string file = "";
            for (int i = 0; i < 50 && Mine(me); i++) { Thread.Sleep(150); file = Json.Str(obs.Call("GetLastReplayBufferReplay", true), "savedReplayPath"); if (file != "" && file != old) break; }
            if (!Mine(me)) return;
            if (file == "" || file == old) throw new DeckException("OBS no ha guardado la repetición");
            Load(file, speed); int dur = 0;
            for (int i = 0; i < 40 && Mine(me) && dur <= 0; i++) { Thread.Sleep(100); int.TryParse(Json.Str(obs.Call("GetMediaInputStatus", true, "inputName", Video), "mediaDuration"), out dur); }
            if (dur <= 0) throw new DeckException("OBS no puede abrir el vídeo de la repetición");
            if (!Mine(me)) return;
            obs.Call("SetMediaInputCursor", true, "inputName", Video, "mediaCursor", Math.Max(0, dur - secs * 1000));
            obs.Call("SetCurrentProgramScene", false, "sceneName", Scene);
            var until = DateTime.UtcNow.AddSeconds(Math.Min(secs, dur / 1000.0) * 100 / speed + 1); // si OBS no avisa del final, vuelve igual
            while (Mine(me) && DateTime.UtcNow < until)
            {
                Thread.Sleep(150);
                if (Json.Str(obs.Call("GetMediaInputStatus", true, "inputName", Video), "mediaState") == "OBS_MEDIA_STATE_ENDED") break;
                if (Json.Str(obs.Call("GetCurrentProgramScene", false), "currentProgramSceneName") != Scene) break; // alguien ha seguido con otra escena
            }
        }
        catch (DeckException e) { if (Mine(me)) { Program.Log("Repetición: " + e.Message); Macros.Tell("Repetición: " + e.Message); } }
        lock (gate) { if (turn != me || !on) return; on = false; }
        Return();
    }
    // Vuelve a la escena de antes solo si nadie ha cambiado mientras tanto.
    static void Return()
    {
        string to; lock (gate) to = back;
        for (int i = 0; i < 20; i++)
            try
            {
                if (to == "" || Json.Str(Program.Obs.Call("GetCurrentProgramScene", false), "currentProgramSceneName") != Scene) return;
                Program.Obs.Call("SetCurrentProgramScene", false, "sceneName", to); return;
            }
            catch (DeckException) { Thread.Sleep(500); }
    }
    static void Load(string file, int speed)
    {
        var obs = Program.Obs; bool have = false;
        foreach (var s in Program.Items(obs.Call("GetSceneList", false), "scenes")) have |= Json.Str(s, "sceneName") == Scene;
        if (!have) obs.Call("CreateScene", false, "sceneName", Scene);
        var set = new Dictionary<string, object> { { "local_file", file }, { "is_local_file", true }, { "looping", false }, { "restart_on_activate", false }, { "close_when_inactive", false }, { "clear_on_media_end", false }, { "speed_percent", speed } };
        if (obs.Call("GetInputSettings", true, "inputName", Video) != null) { obs.Call("SetInputSettings", false, "inputName", Video, "inputSettings", set); return; }
        var made = obs.Call("CreateInput", false, "sceneName", Scene, "inputName", Video, "inputKind", "ffmpeg_source", "inputSettings", set);
        var size = obs.Call("GetVideoSettings", true); int w, h, id; int.TryParse(Json.Str(size, "baseWidth"), out w); int.TryParse(Json.Str(size, "baseHeight"), out h); int.TryParse(Json.Str(made, "sceneItemId"), out id);
        if (w > 0 && h > 0) obs.Call("SetSceneItemTransform", true, "sceneName", Scene, "sceneItemId", id, "sceneItemTransform", new Dictionary<string, object> { { "boundsType", "OBS_BOUNDS_SCALE_INNER" }, { "boundsWidth", w }, { "boundsHeight", h }, { "boundsAlignment", 0 }, { "positionX", 0 }, { "positionY", 0 }, { "alignment", 5 } });
        obs.Call("SetInputMute", true, "inputName", Video, "inputMuted", true); // a cámara lenta el sonido molesta
    }
}

// 2. Votación del chat. Valor: "canal\npregunta\nopción\nopción…". Se vota con el número o con el texto; cuenta el último voto de cada persona.
class Poll : Tool
{
    class Vote { public string Room, Ask; public string[] Options; public bool Open, Shown; public readonly Dictionary<string, int> By = new Dictionary<string, int>(); public DateTime Began; }
    static readonly object gate = new object(); static readonly Dictionary<string, Vote> list = new Dictionary<string, Vote>();
    public override string Name { get { return "Votación"; } }
    static Vote Read(string v)
    {
        var p = v.Split('\n'); if (p.Length < 2) throw new DeckException("falta el canal de Twitch");
        Chat.Check(p[0]); return Make(p[0], p[1], p.Skip(2).ToArray());
    }
    static Vote Make(string room, string ask, string[] options)
    {
        options = options.Select(x => x.Trim()).Where(x => x != "").ToArray();
        if (ask.Trim() == "" || ask.Length > 80) throw new DeckException("escribe una pregunta de 80 letras como mucho");
        if (options.Length < 2 || options.Length > 6 || options.Any(x => x.Length > 30)) throw new DeckException("la votación necesita de 2 a 6 opciones de 30 letras como mucho");
        return new Vote { Room = room, Ask = ask.Trim(), Options = options };
    }
    public override void Check(string v) { Read(v); }
    static Vote Of(string v) { Vote o; if (!list.TryGetValue(v, out o)) list[v] = o = Read(v); return o; }
    public override bool On(string v) { lock (gate) { Vote o; return list.TryGetValue(v, out o) && o.Open; } }
    public static bool Wants(string room) { lock (gate) return list.Values.Any(o => o.Open && o.Room == room); }
    public static void Hear(string room, string login, string text)
    {
        lock (gate) foreach (var o in list.Values)
        {
            if (!o.Open || o.Room != room) continue;
            string t = text.Trim().TrimStart('!', '#').Trim(); int n;
            if (!int.TryParse(t, out n)) n = Array.FindIndex(o.Options, x => string.Equals(x, t, StringComparison.OrdinalIgnoreCase)) + 1;
            if (n >= 1 && n <= o.Options.Length) o.By[login] = n - 1;
        }
    }
    static int Pct(Vote o, int i) { return o.By.Count == 0 ? 0 : (int)Math.Round(o.By.Values.Count(x => x == i) * 100.0 / o.By.Count); }
    public override List<object> View(string v, string who)
    {
        Read(v); var r = new List<object>(); string room = v.Split('\n')[0], state = Chat.Status(room);
        lock (gate)
        {
            var o = Of(v);
            r.Add(Text(o.Open ? "Votando en el chat de " + room : o.By.Count > 0 ? "Votación cerrada" : "Todavía no ha empezado", o.Open ? "bien" : "")); if (o.Open && state != "") r.Add(Text(state, "ojo"));
            r.Add(Head(o.Ask)); for (int i = 0; i < o.Options.Length; i++) r.Add(Bar((i + 1) + ". " + o.Options[i], Pct(o, i), o.By.Values.Count(x => x == i) + " votos"));
            r.Add(Text("Han votado " + o.By.Count + (o.By.Count == 1 ? " persona" : " personas") + ".", ""));
            r.Add(Row(o.Open ? Btn("Cerrar votación", "no", "que", "cierra") : Btn(o.By.Count > 0 ? "Empezar otra vez" : "Empezar", o.By.Count > 0 ? "seguro" : "va", "que", "abre")));
            r.Add(Row(Btn(o.Shown ? "Quitar de OBS" : "Mostrar en OBS", o.Shown ? "si" : "", "que", "ver"))); var s = Seen(); if (s != null) r.Add(s);
            if (!o.Open) { r.Add(Head("Cambiar la votación")); r.Add(Field("p", "Pregunta", o.Ask, 80, "")); r.Add(Field("o", "Opciones, separadas por comas", string.Join(", ", o.Options), 200, "Cambiar", "que", "cambia")); }
        }
        return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"), room = v.Split('\n')[0]; Read(v);
        lock (gate)
        {
            var o = Of(v);
            if (what == "abre") { o.By.Clear(); o.Open = o.Shown = true; o.Began = DateTime.UtcNow; }
            else if (what == "cierra") o.Open = false;
            else if (what == "ver") o.Shown = !o.Shown;
            else if (what == "cambia") { if (o.Open) throw new DeckException("Cierra antes la votación"); var n = Make(o.Room, One(Q(q, "p"), 200), One(Q(q, "o"), 400).Split(',')); n.Shown = o.Shown; list[v] = n; return "Votación cambiada"; }
            else throw new DeckException("Orden desconocida");
        }
        if (what == "abre") { Chat.Join(room); return "Votación abierta"; }
        return null;
    }
    public new static void Paint(Dictionary<string, object> d)
    {
        lock (gate) { var o = list.Values.FirstOrDefault(x => x.Shown); if (o == null) return; d["voto"] = new Dictionary<string, object> { { "q", o.Ask }, { "abierta", o.Open }, { "n", o.By.Count }, { "ops", o.Options.Select((x, i) => (object)new object[] { x, Pct(o, i) }).ToArray() } }; }
    }
}

// 3. Sorteo entre quienes escriban una palabra en el chat. Valor: "canal\npalabra".
class Raffle : Tool
{
    class Draw { public string Room, Word; public bool Open, Shown; public string Winner = ""; public int N; public readonly Dictionary<string, string> In = new Dictionary<string, string>(); public readonly List<string> Won = new List<string>(); }
    static readonly object gate = new object(); static readonly Dictionary<string, Draw> list = new Dictionary<string, Draw>();
    public override string Name { get { return "Sorteo"; } }
    static Draw Read(string v)
    {
        var p = v.Split('\n'); if (p.Length != 2) throw new DeckException("falta la palabra del sorteo"); Chat.Check(p[0]);
        if (p[1].Trim() == "" || p[1].Length > 30) throw new DeckException("escribe la palabra del sorteo, de 30 letras como mucho");
        return new Draw { Room = p[0], Word = p[1].Trim() };
    }
    public override void Check(string v) { Read(v); }
    static Draw Of(string v) { Draw o; if (!list.TryGetValue(v, out o)) list[v] = o = Read(v); return o; }
    public override bool On(string v) { lock (gate) { Draw o; return list.TryGetValue(v, out o) && o.Open; } }
    public static bool Wants(string room) { lock (gate) return list.Values.Any(o => o.Open && o.Room == room); }
    public static void Hear(string room, string login, string who, string text) { lock (gate) foreach (var o in list.Values) if (o.Open && o.Room == room && string.Equals(text.Trim(), o.Word, StringComparison.OrdinalIgnoreCase)) o.In[login] = who; }
    public override List<object> View(string v, string who)
    {
        Read(v); var r = new List<object>(); string state = Chat.Status(v.Split('\n')[0]);
        lock (gate)
        {
            var o = Of(v); int left = o.In.Keys.Count(x => !o.Won.Contains(x));
            r.Add(Text(o.Open ? "Se apunta quien escriba «" + o.Word + "» en el chat" : o.In.Count > 0 ? "Inscripción cerrada" : "Todavía no ha empezado", o.Open ? "bien" : "")); if (o.Open && state != "") r.Add(Text(state, "ojo"));
            r.Add(Text(o.In.Count.ToString(), "grande")); r.Add(Text(o.In.Count == 1 ? "persona apuntada" : "personas apuntadas", "centro"));
            if (o.Winner != "") r.Add(Text("Ha salido: " + o.Winner, "grande2"));
            r.Add(Row(Btn("Sortear", left > 0 ? "va" : "off", "que", "saca"))); r.Add(Row(o.Open ? Btn("Cerrar inscripción", "", "que", "cierra") : Btn(o.In.Count > 0 ? "Sorteo nuevo" : "Abrir inscripción", o.In.Count > 0 ? "seguro" : "va", "que", "abre"), Btn(o.Shown ? "Quitar de OBS" : "Mostrar en OBS", o.Shown ? "si" : "", "que", "ver")));
            r.Add(Text("Quien ya ha ganado no vuelve a salir hasta el sorteo siguiente.", "")); var s = Seen(); if (s != null) r.Add(s);
        }
        return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"), room = v.Split('\n')[0]; Read(v);
        lock (gate)
        {
            var o = Of(v);
            if (what == "abre") { o.In.Clear(); o.Won.Clear(); o.Winner = ""; o.Open = o.Shown = true; }
            else if (what == "cierra") o.Open = false;
            else if (what == "ver") o.Shown = !o.Shown;
            else if (what == "saca")
            {
                var can = o.In.Keys.Where(x => !o.Won.Contains(x)).ToList(); if (can.Count == 0) throw new DeckException("No queda nadie por salir");
                string one = can[Dice(can.Count)]; o.Won.Add(one); o.Winner = o.In[one]; o.N++; o.Shown = true; return "Ha salido " + o.Winner;
            }
            else throw new DeckException("Orden desconocida");
        }
        if (what == "abre") { Chat.Join(room); return "Inscripción abierta"; }
        return null;
    }
    public new static void Paint(Dictionary<string, object> d) { lock (gate) { var o = list.Values.FirstOrDefault(x => x.Shown); if (o != null) d["sorteo"] = new Dictionary<string, object> { { "palabra", o.Word }, { "abierto", o.Open }, { "n", o.In.Count }, { "gana", o.Winner }, { "vez", o.N } }; } }
}

// 4. Preguntas del público, desde una página abierta con un código QR en la misma red. No pide el PIN y solo admite preguntas mientras están abiertas.
class Questions : Tool
{
    class Sent { public int N; public string Who, Text, Ip; public bool Shown; }
    static readonly object gate = new object(); static readonly List<Sent> list = new List<Sent>(); static readonly Dictionary<string, DateTime> last = new Dictionary<string, DateTime>();
    static bool open, show; static string code = "", picture = "", url = "", title = ""; static int n;
    const string Room = "?preguntas"; const int Wait = 20;
    public override string Name { get { return "Preguntas del público"; } }
    public override void Check(string v) { if (v.Length > 60 || v.Contains("\n")) throw new DeckException("el título de las preguntas puede tener 60 letras como mucho"); }
    public override bool On(string v) { lock (gate) return open; }
    static void Open(string v)
    {
        string at = Window.Address; if (!at.StartsWith("http")) throw new DeckException("Este PC no está conectado a ninguna red");
        lock (gate)
        {
            open = true; title = v.Trim(); if (code != "") return;
            const string Abc = "abcdefghjkmnpqrstuvwxyz23456789"; var c = new char[6]; for (int i = 0; i < 6; i++) c[i] = Abc[Dice(Abc.Length)];
            code = new string(c); url = at + "/p/" + code;
            using (var img = Qr.Draw(url, 6)) using (var ms = new MemoryStream()) { img.Save(ms, Dr.Imaging.ImageFormat.Png); picture = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray()); }
        }
    }
    public override List<object> View(string v, string who)
    {
        var r = new List<object>(); int up = Graphic.Commenting(Room);
        lock (gate)
        {
            r.Add(Text(open ? "Se pueden enviar preguntas" : "Cerradas", open ? "bien" : ""));
            r.Add(Row(open ? Btn("Cerrar", "no", "que", "cierra") : Btn("Abrir", "va", "que", "abre"), Btn(show ? "Quitar el QR de OBS" : "QR en OBS", show ? "si" : open ? "" : "off", "que", "qr")));
            if (open) { r.Add(Picture(picture)); r.Add(Text(url, "centro")); r.Add(Text("Solo funciona con teléfonos conectados a la misma wifi que este PC.", "")); }
            r.Add(Head(list.Count == 0 ? "Aún no hay preguntas" : "Preguntas: " + list.Count));
            foreach (var x in Enumerable.Reverse(list)) r.Add(Item(x.Text, x.Who == "" ? "Sin nombre" : x.Who, up == x.N ? "aire" : x.Shown ? "hecho" : "", up == x.N ? Btn("Quitar", "si", "que", "calla") : Btn("Mostrar", "", "que", "saca", "n", x.N), Btn("Borrar", "", "que", "borra", "n", x.N)));
            if (list.Count > 1) r.Add(Row(Btn("Borrar todas", "seguro", "que", "vacia")));
        }
        var s = Seen(); if (s != null) r.Add(s); return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"); int k = N(q, "n");
        if (what == "abre") { Open(v); return "Ya se pueden enviar preguntas"; }
        if (what == "calla") { Graphic.Quiet(); return null; }
        Sent one;
        lock (gate)
        {
            if (what == "cierra") { open = show = false; return null; }
            if (what == "qr") { show = !show; return null; }
            if (what == "vacia") { list.Clear(); return null; }
            one = list.Find(x => x.N == k); if (one == null) throw new DeckException("Esa pregunta ya no está");
            if (what == "borra") { list.Remove(one); return null; }
            if (what != "saca") throw new DeckException("Orden desconocida"); one.Shown = true;
        }
        return Graphic.Comment(Room, one.N, "", "", one.Who == "" ? "Pregunta del público" : one.Who, one.Text, "");
    }
    // Lo que ve el público. Todo lo que escriben se trata como texto.
    public static string Route(string method, string path, string body, string ip, ref string type, ref int status)
    {
        string t;
        lock (gate) { t = title; if (!open || path != "/p/" + code) { status = 404; if (method != "GET") throw new DeckException("Ahora no se pueden enviar preguntas"); type = "text/html"; return Page.Replace("{T}", "Preguntas").Replace("{F}", "<p>Ahora no se pueden enviar preguntas.</p>"); } }
        if (method == "GET") { type = "text/html"; return Page.Replace("{T}", WebUtility.HtmlEncode(t == "" ? "Envía tu pregunta" : t)).Replace("{F}", FormPage); }
        if (method != "POST") { status = 404; throw new DeckException("No encontrado"); }
        Dictionary<string, object> q; try { q = Json.Parse(body); } catch (Exception) { q = null; }
        string text = One(new string(Json.Str(q, "texto").Select(c => char.IsControl(c) ? ' ' : c).ToArray()), 280), name = One(new string(Json.Str(q, "nombre").Where(c => !char.IsControl(c)).ToArray()), 30);
        if (text.Length < 3) throw new DeckException("Escribe tu pregunta");
        lock (gate)
        {
            DateTime was; if (last.TryGetValue(ip, out was) && (DateTime.UtcNow - was).TotalSeconds < Wait) throw new DeckException("Espera un poco antes de enviar otra");
            if (list.Count(x => x.Ip == ip) >= 10) throw new DeckException("Ya has enviado bastantes preguntas"); if (list.Count >= 200) throw new DeckException("Hay demasiadas preguntas. Prueba más tarde");
            if (last.Count > 2000) last.Clear(); last[ip] = DateTime.UtcNow; list.Add(new Sent { N = ++n, Who = name, Text = text, Ip = ip });
        }
        return "{\"ok\":true}";
    }
    const string FormPage = "<form id='f'><input id='n' maxlength='30' placeholder='Tu nombre (opcional)' aria-label='Tu nombre'><textarea id='t' maxlength='280' rows='5' placeholder='Escribe tu pregunta' aria-label='Tu pregunta'></textarea><button id='b'>Enviar</button><p id='m' role='status'></p></form><script>var f=document.getElementById('f'),b=document.getElementById('b'),m=document.getElementById('m'),t=document.getElementById('t');f.onsubmit=function(e){e.preventDefault();if(b.disabled)return;b.disabled=true;var x=new XMLHttpRequest();x.open('POST',location.pathname);x.onload=function(){var d={};try{d=JSON.parse(x.responseText)}catch(z){}m.textContent=x.status===200?'Enviada. ¡Gracias!':d.error||'No se pudo enviar';if(x.status===200)t.value='';b.disabled=false};x.onerror=function(){m.textContent='Sin conexión';b.disabled=false};x.send(JSON.stringify({texto:t.value,nombre:document.getElementById('n').value}))}</script>";
    const string Page = "<!DOCTYPE html><html lang='es'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>{T}</title><style>body{margin:0;padding:24px;background:#0b0d10;color:#f2f3f5;font:18px/1.4 'Segoe UI',system-ui,sans-serif}h1{font-size:26px;margin:0 0 16px}form,h1,p{max-width:480px;margin-left:auto;margin-right:auto}input,textarea,button{display:block;box-sizing:border-box;width:100%;margin:0 0 12px;padding:14px;border:2px solid #555b64;border-radius:10px;background:#15181d;color:#fff;font:inherit}button{border:0;background:#3ecf8e;color:#04150d;font-weight:600}button:disabled{opacity:.5}</style></head><body><h1>{T}</h1>{F}</body></html>";
    public new static void Paint(Dictionary<string, object> d) { lock (gate) if (open && show) d["qr"] = new Dictionary<string, object> { { "png", picture }, { "texto", title == "" ? "Envía tu pregunta" : title } }; }
}

// 5. Texto en movimiento, abajo. Valor: "velocidad\nfrase\nfrase…", con velocidad 1 a 3.
class Ticker : Tool
{
    static readonly object gate = new object(); static List<string> lines; static string of = "", speed = "2"; static bool on; static int turn;
    public override string Name { get { return "Texto en movimiento"; } }
    static List<string> Read(string v)
    {
        var p = v.Split('\n'); if (p[0] != "1" && p[0] != "2" && p[0] != "3") throw new DeckException("elige la velocidad del texto");
        var l = p.Skip(1).Select(x => x.Trim()).Where(x => x != "").ToList(); if (l.Count > 30 || l.Any(x => x.Length > 200)) throw new DeckException("puede haber 30 frases de 200 letras como mucho"); return l;
    }
    public override void Check(string v) { Read(v); }
    static void Use(string v) { if (of != v) { lines = Read(v); of = v; speed = v.Substring(0, 1); turn++; } }
    public override bool On(string v) { lock (gate) return on && of == v; }
    public override List<object> View(string v, string who)
    {
        var r = new List<object>(); bool up; List<string> l;
        lock (gate) { up = on && of == v; l = of == v ? lines.ToList() : Read(v); }
        r.Add(Row(Btn(up ? "Quitar de pantalla" : "Poner en pantalla", up ? "si" : l.Count > 0 ? "va" : "off", "que", "ver"))); var s = Seen(); if (s != null) r.Add(s);
        r.Add(Field("texto", "Frase nueva", "", 200, "Añadir", "que", "mas"));
        for (int i = 0; i < l.Count; i++) r.Add(Item(l[i], "", "", Btn("Quitar", "", "que", "menos", "n", i, "era", l[i])));
        r.Add(Text("Las frases que añadas aquí duran hasta que se cierre MiDeck. Las fijas se escriben en el editor.", "")); return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"), t = One(Q(q, "texto"), 200); int k = N(q, "n");
        lock (gate)
        {
            bool same = of == v; Use(v);
            if (what == "ver") { if (!(on && same) && lines.Count == 0) throw new DeckException("Escribe antes una frase"); on = !(on && same); }
            else if (what == "mas") { if (t == "") throw new DeckException("Escribe la frase"); if (lines.Count >= 30) throw new DeckException("Puede haber 30 frases como mucho"); lines.Add(t); turn++; }
            else if (what == "menos") { if (k < 0 || k >= lines.Count || lines[k] != Q(q, "era")) throw new DeckException("Esa frase ya no está"); lines.RemoveAt(k); turn++; if (lines.Count == 0) on = false; }
            else throw new DeckException("Orden desconocida");
        }
        return null;
    }
    public new static void Paint(Dictionary<string, object> d) { lock (gate) if (on) d["cinta"] = new Dictionary<string, object> { { "n", turn }, { "v", int.Parse(speed) }, { "t", lines.ToArray() } }; }
}

// 6. Patrocinadores: logos que van rotando, con el tiempo que ha salido cada uno. Valor: "segundos\nesquina\ntamaño\nimagen|nombre…".
class Sponsors : Tool
{
    class Set { public int Secs, Size; public string Corner; public List<string[]> All = new List<string[]>(); }
    static readonly object gate = new object(); static string of = ""; static Set set; static bool on; static DateTime began, counted; static Dictionary<string, object> times; static int unsaved;
    public override string Name { get { return "Patrocinadores"; } }
    static Set Read(string v)
    {
        var p = v.Split('\n'); var s = new Set();
        if (p.Length < 3 || !int.TryParse(p[0], out s.Secs) || s.Secs < 3 || s.Secs > 600 || Array.IndexOf(new[] { "ai", "ad", "bi", "bd" }, p[1]) < 0 || !int.TryParse(p[2], out s.Size) || s.Size < 4 || s.Size > 40) throw new DeckException("cada logo puede durar de 3 a 600 segundos");
        s.Corner = p[1];
        foreach (string x in p.Skip(3)) { var a = x.Split(new[] { '|' }, 2); if (a.Length != 2 || !System.Text.RegularExpressions.Regex.IsMatch(a[0], "^[0-9a-f]{16}\\z") || a[1].Trim() == "" || a[1].Length > 40) throw new DeckException("cada patrocinador necesita un logo y un nombre de 40 letras como mucho"); s.All.Add(a); }
        if (s.All.Count > 30) throw new DeckException("puede haber 30 patrocinadores como mucho"); return s;
    }
    public override void Check(string v) { Read(v); }
    public override bool On(string v) { lock (gate) return on && of == v; }
    public static bool Has(string id) { foreach (var b in Program.Buttons()) foreach (var x in new[] { b, Program.Hold(b) }) if (Json.Str(x, "tipo") == "patrocinadores" && Json.Str(x, "valor").Contains("\n" + id + "|")) return true; return false; }
    static Dictionary<string, object> Times { get { return times ?? (times = Store.Get("patrocinadores")); } }
    static double Time(string id) { double t; return double.TryParse(Json.Str(Times, id), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out t) || double.TryParse(Json.Str(Times, id), out t) ? t : 0; }
    static int At(DateTime now) { return (int)((now - began).TotalSeconds / set.Secs) % set.All.Count; }
    // Solo cuenta mientras OBS lo está mostrando de verdad: se llama cada vez que pide los gráficos.
    static void Count(DateTime now)
    {
        double gone = (now - counted).TotalSeconds; counted = now; if (gone <= 0 || gone > 2) return;
        string id = set.All[At(now)][0]; Times[id] = Math.Round(Time(id) + gone, 2); if (++unsaved >= 60) { unsaved = 0; Store.Set("patrocinadores", new Dictionary<string, object>(Times)); }
    }
    public override List<object> View(string v, string who)
    {
        var s = Read(v); var r = new List<object>();
        lock (gate)
        {
            bool up = on && of == v; int at = up ? At(DateTime.UtcNow) : -1;
            r.Add(Row(Btn(up ? "Quitar de pantalla" : "Poner en pantalla", up ? "si" : s.All.Count > 0 ? "va" : "off", "que", "ver"))); var seen = Seen(); if (seen != null) r.Add(seen);
            r.Add(Head("Tiempo en pantalla")); if (s.All.Count == 0) r.Add(Text("Añade los logos en el editor.", ""));
            for (int i = 0; i < s.All.Count; i++) r.Add(Item(s.All[i][1], Ago(Time(s.All[i][0])), i == at ? "aire" : ""));
            if (s.All.Count > 0) r.Add(Row(Btn("Poner los tiempos a cero", "seguro", "que", "cero")));
        }
        return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        var s = Read(v); string what = Q(q, "que");
        lock (gate)
        {
            if (what == "ver") { bool up = on && of == v; if (!up && s.All.Count == 0) throw new DeckException("Añade antes los logos en el editor"); on = !up; of = v; set = s; began = DateTime.UtcNow; counted = DateTime.MinValue; Store.Set("patrocinadores", new Dictionary<string, object>(Times)); }
            else if (what == "cero") { foreach (var x in s.All) Times.Remove(x[0]); Store.Set("patrocinadores", new Dictionary<string, object>(Times)); return "Tiempos a cero"; }
            else throw new DeckException("Orden desconocida");
        }
        return null;
    }
    public new static void Paint(Dictionary<string, object> d)
    {
        lock (gate) { if (!on) return; var now = DateTime.UtcNow; Count(now); d["patro"] = new Dictionary<string, object> { { "id", set.All[At(now)][0] }, { "en", set.Corner }, { "tam", set.Size } }; }
    }
}

// ATEM: ajustes de las cámaras Blackmagic, croma y fotos guardadas.
static partial class Atem
{
    static readonly Dictionary<string, double[]> cams = new Dictionary<string, double[]>(); // "cámara.grupo.dato"
    static readonly SortedDictionary<int, string> stills = new SortedDictionary<int, string>(); static readonly SortedDictionary<int, int> players = new SortedDictionary<int, int>(); // reproductor y foto puesta; -1 si es un clip
    static readonly Dictionary<int, int[]> newKey = new Dictionary<int, int[]>(), oldKey = new Dictionary<int, int[]>();
    static int S16(byte[] b, int i) { return (short)U16(b, i); }
    static byte[] B16(int v) { return new[] { (byte)(v >> 8), (byte)v }; }

    static bool ReadTools(string name, byte[] b, int d, int n)
    {
        if (name == "CCdP" && n >= 18)
        {
            int type = b[d + 3], size = type == 0 || type == 1 ? 1 : type == 3 ? 4 : 2, many = U16(b, d + (size == 1 ? 4 : size == 2 ? 6 : 8)); if (type != 0x80 && type > 3) return true;
            many = Math.Min(many, (n - 16) / size); var v = new double[Math.Max(0, many)];
            for (int i = 0; i < many; i++) { int at = d + 16 + i * size; v[i] = size == 1 ? (sbyte)b[at] : size == 4 ? I32(b, at) : type == 0x80 ? S16(b, at) / 2048.0 : S16(b, at); }
            if (many > 0) cams[b[d] + "." + b[d + 1] + "." + b[d + 2]] = v;
        }
        else if (name == "MPfe" && n >= 24) { if (b[d] == 0) { int i = U16(b, d + 2); if (b[d + 4] == 1) { string s = Text(b, d + 24, Math.Min(b[d + 23], n - 24)); stills[i] = s == "" ? "Foto " + (i + 1) : s; } else stills.Remove(i); } }
        else if (name == "MPCE" && n >= 4) players[b[d]] = b[d + 1] == 1 ? b[d + 2] : -1;
        else if (name == "KACk" && n >= 12 && b[d] == 0) { var v = new int[5]; for (int i = 0; i < 5; i++) v[i] = U16(b, d + 2 + i * 2); newKey[b[d + 1] + 1] = v; }
        else if (name == "KeCk" && n >= 11 && b[d] == 0) oldKey[b[d + 1] + 1] = new[] { U16(b, d + 2), U16(b, d + 4), U16(b, d + 6), U16(b, d + 8), b[d + 10] };
        else return false;
        return true;
    }
    static void ClearTools() { cams.Clear(); stills.Clear(); players.Clear(); newKey.Clear(); oldKey.Clear(); }

    public static double[] Cam(int cam, int group, int what) { lock (gate) { double[] v; return cams.TryGetValue(cam + "." + group + "." + what, out v) ? (double[])v.Clone() : null; } }
    // Tipos: 0 orden, 1 de 8 bits, 2 de 16, 3 de 32 y 128 con decimales.
    public static void SetCam(int cam, int group, int what, int type, params double[] v)
    {
        var m = new byte[24]; m[0] = (byte)cam; m[1] = (byte)group; m[2] = (byte)what; m[4] = (byte)type; int size = type <= 1 ? 1 : type == 3 ? 4 : 2;
        B16(v.Length).CopyTo(m, size == 1 ? 6 : size == 2 ? 8 : 10);
        for (int i = 0; i < v.Length; i++)
        {
            int x = (int)Math.Round(type == 128 ? v[i] * 2048 : v[i]);
            if (size == 1) m[16 + i] = (byte)(sbyte)x; else if (size == 2) B16(x).CopyTo(m, 16 + 2 * i); else B32(x).CopyTo(m, 16 + 4 * i);
        }
        Send("CCmd", m);
        if (v.Length > 0) lock (gate) cams[cam + "." + group + "." + what] = v;
    }
    public static List<KeyValuePair<int, string>> Cameras() { lock (gate) return sources.Values.Where(x => x.Kind == 0 && x.Id > 0).Select(x => new KeyValuePair<int, string>(x.Id, x.Name)).ToList(); }
    public static List<KeyValuePair<int, string>> Sources() { lock (gate) return sources.Values.Select(x => new KeyValuePair<int, string>(x.Id, x.Name)).ToList(); }
    public static List<KeyValuePair<int, string>> Stills() { lock (gate) return stills.ToList(); }
    public static List<KeyValuePair<int, int>> Players() { lock (gate) return players.ToList(); }
    public static void PutStill(int player, int still)
    {
        lock (gate) { if (!ready) throw new DeckException(State()); if (!players.ContainsKey(player) || !stills.ContainsKey(still)) throw new DeckException("Esa foto ya no está en el ATEM"); }
        Send("MPSS", 3, (byte)player, 1, (byte)still, 0, 0, 0, 0);
    }
    // Un Key: si está puesto, su tipo (1 es croma), su cámara y sus ajustes. null si ese ATEM no lo tiene.
    public class Keyer { public bool On, Advanced; public int Kind = -1, Fill; public int[] Set; }
    public static Keyer KeyerOf(int n)
    {
        lock (gate)
        {
            var k = new Keyer(); if (!key.TryGetValue(n, out k.On)) return null;
            if (!keyKind.TryGetValue(n, out k.Kind)) k.Kind = -1; keyFill.TryGetValue(n, out k.Fill); int[] s;
            if (newKey.TryGetValue(n, out s)) { k.Advanced = true; k.Set = (int[])s.Clone(); } else if (oldKey.TryGetValue(n, out s)) k.Set = (int[])s.Clone();
            return k;
        }
    }
    public static void KeyFill(int n, int source) { lock (gate) if (!sources.ContainsKey(source)) throw new DeckException("Este ATEM no tiene la entrada " + source); Send("CKeF", 0, (byte)(n - 1), (byte)(source >> 8), (byte)source); }
    public static void KeyChroma(int n) { Send("CKTp", 1, 0, (byte)(n - 1), 1, 0, 0, 0, 0); }
    public static void KeySet(int n, int which, int value)
    {
        var k = KeyerOf(n); if (k == null || k.Set == null || which < 0 || which >= k.Set.Length) throw new DeckException("El ATEM no admite ese ajuste");
        if (k.Advanced) { var m = new byte[28]; B16(1 << which).CopyTo(m, 0); m[3] = (byte)(n - 1); B16(value).CopyTo(m, 4 + which * 2); Send("CACK", m); lock (gate) if (newKey.ContainsKey(n)) newKey[n][which] = value; }
        else { var m = new byte[16]; m[0] = (byte)(1 << which); m[2] = (byte)(n - 1); if (which < 4) B16(value).CopyTo(m, 4 + which * 2); else m[12] = (byte)value; Send("CKCk", m); lock (gate) if (oldKey.ContainsKey(n)) oldKey[n][which] = value; }
    }
}

// 7. Ajustes de cámara por el ATEM. Valor: número de cámara, o vacío para elegirla en el teléfono.
class CameraTool : Tool
{
    static readonly object gate = new object(); static readonly Dictionary<string, int> picked = new Dictionary<string, int>();
    public override string Name { get { return "Ajustes de cámara"; } }
    public override void Check(string v) { int n; if (v != "" && (!int.TryParse(v, out n) || n < 1 || n > 40)) throw new DeckException("elige una cámara"); }
    static int Cam(string v, string who, List<KeyValuePair<int, string>> all) { int n; if (int.TryParse(v, out n)) return n; lock (gate) if (picked.TryGetValue(who, out n) && all.Exists(x => x.Key == n)) return n; return all.Count > 0 ? all[0].Key : 0; }
    static readonly int[] Shutters = { 50, 60, 100, 120, 250, 500, 1000 };
    // Nombre, grupo, dato, tipo, posición dentro del dato, mínimo, máximo, salto y unidad.
    static readonly object[][] Sliders = {
        new object[] { "Iris", 0, 3, 128, 0, 0.0, 1.0, .01, "" }, new object[] { "Foco", 0, 0, 128, 0, 0.0, 1.0, .005, "" }, new object[] { "Ganancia", 1, 13, 1, 0, -12.0, 36.0, 1.0, " dB" },
        new object[] { "Temperatura", 1, 2, 2, 0, 2500.0, 10000.0, 50.0, " K" }, new object[] { "Tinte", 1, 2, 2, 1, -50.0, 50.0, 1.0, "" },
        new object[] { "Contraste", 8, 4, 128, 1, 0.0, 2.0, .02, "" }, new object[] { "Color", 8, 6, 128, 1, 0.0, 2.0, .02, "" }, new object[] { "Luces", 8, 2, 128, 3, 0.0, 4.0, .02, "" }, new object[] { "Medios", 8, 1, 128, 3, -1.0, 1.0, .01, "" }, new object[] { "Sombras", 8, 0, 128, 3, -.5, .5, .005, "" } };
    public override List<object> View(string v, string who)
    {
        var r = new List<object>(); var all = Atem.Cameras(); int cam = Cam(v, who, all);
        if (!Atem.Connected) { r.Add(Text(Atem.Status(), "ojo")); return r; }
        if (v == "") for (int i = 0; i < all.Count; i += 4) r.Add(Row(all.Skip(i).Take(4).Select(x => Btn(x.Value, x.Key == cam ? "si" : "", "que", "camara", "n", x.Key)).ToArray()));
        else r.Add(Head(all.Where(x => x.Key == cam).Select(x => x.Value).FirstOrDefault() ?? "Cámara " + cam));
        int n = 0; var rows = new List<object>();
        foreach (var s in Sliders) { var now = Atem.Cam(cam, (int)s[1], (int)s[2]); if (now != null && now.Length > (int)s[4]) rows.Add(Range("a" + n, (string)s[0], Math.Round(now[(int)s[4]], 3), (double)s[5], (double)s[6], (double)s[7], (string)s[8], "que", "pon", "cual", n, "cam", cam)); n++; }
        if (rows.Count == 0) { r.Add(Text("El ATEM no da datos de esta cámara. Funciona con cámaras Blackmagic compatibles, conectadas al ATEM de ida y vuelta (HDMI con control, o SDI de retorno).", "ojo")); return r; }
        r.Add(Row(Btn("Enfoque automático", "", "que", "foco", "cam", cam), Btn("Iris automático", "", "que", "iris", "cam", cam))); r.AddRange(rows);
        var open = Atem.Cam(cam, 1, 5);
        if (open != null) { r.Add(Head("Obturador")); r.Add(Row(Shutters.Take(4).Select(x => Shutter(x, open[0], cam)).ToArray())); r.Add(Row(Shutters.Skip(4).Select(x => Shutter(x, open[0], cam)).ToArray())); }
        r.Add(Row(Btn("Color como de fábrica", "seguro", "que", "color", "cam", cam))); return r;
    }
    static object Shutter(int x, double now, int cam) { return Btn("1/" + x, Math.Abs(now - 1000000.0 / x) < 20 ? "si" : "", "que", "obturador", "n", x, "cam", cam); }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"); int n = N(q, "n"), cam = N(q, "cam"), k = N(q, "cual");
        if (what == "camara") { lock (gate) picked[who] = n; return null; }
        if (cam < 1 || cam > 40 || v != "" && v != cam.ToString()) throw new DeckException("Elige una cámara");
        if (what == "foco") { Atem.SetCam(cam, 0, 1, 0); return "Enfocando"; }
        if (what == "iris") { Atem.SetCam(cam, 0, 5, 0); return "Iris automático"; }
        if (what == "obturador" && Array.IndexOf(Shutters, n) >= 0) { Atem.SetCam(cam, 1, 5, 3, Math.Round(1000000.0 / n)); return null; }
        if (what == "color") { Atem.SetCam(cam, 8, 0, 128, 0, 0, 0, 0); Atem.SetCam(cam, 8, 1, 128, 0, 0, 0, 0); Atem.SetCam(cam, 8, 2, 128, 1, 1, 1, 1); Atem.SetCam(cam, 8, 4, 128, .5, 1); Atem.SetCam(cam, 8, 6, 128, 0, 1); return "Color como de fábrica"; }
        if (what != "pon" || k < 0 || k >= Sliders.Length) throw new DeckException("Orden desconocida");
        var s = Sliders[k]; var now = Atem.Cam(cam, (int)s[1], (int)s[2]); if (now == null || now.Length <= (int)s[4]) throw new DeckException("La cámara no admite ese ajuste");
        now[(int)s[4]] = Math.Max((double)s[5], Math.Min((double)s[6], F(q, "valor"))); Atem.SetCam(cam, (int)s[1], (int)s[2], (int)s[3], now); return null;
    }
}

// 8. Croma del ATEM. Valor: número del Key.
class ChromaTool : Tool
{
    public override string Name { get { return "Croma del ATEM"; } }
    public override void Check(string v) { if (v.Length != 1 || v[0] < '1' || v[0] > '4') throw new DeckException("elige un Key del 1 al 4"); }
    public override bool On(string v) { return v != "" && Atem.On("key:" + v); }
    static readonly string[] New = { "Persona", "Fondo", "Borde", "Quitar reflejo verde", "Quitar brillo" }, Old = { "Tono", "Ganancia", "Recorte de luz", "Elevación" };
    public override List<object> View(string v, string who)
    {
        var r = new List<object>(); int n = int.Parse(v); if (!Atem.Connected) { r.Add(Text(Atem.Status(), "ojo")); return r; }
        var k = Atem.KeyerOf(n); if (k == null) { r.Add(Text("Este ATEM no tiene el Key " + n + ".", "ojo")); return r; }
        if (k.Kind != 1) { r.Add(Text("El Key " + n + " no está preparado como croma.", "ojo")); r.Add(Row(Btn("Prepararlo como croma", k.On ? "seguro" : "va", "que", "tipo"))); return r; }
        r.Add(Row(Btn(k.On ? "Quitar el croma" : "Poner el croma", k.On ? "si" : "va", "que", "ver"))); r.Add(Head("Cámara con el fondo verde"));
        var all = Atem.Cameras(); for (int i = 0; i < all.Count; i += 4) r.Add(Row(all.Skip(i).Take(4).Select(x => Btn(x.Value, x.Key == k.Fill ? "si" : "", "que", "camara", "n", x.Key)).ToArray()));
        if (k.Set != null) { r.Add(Head("Ajustes")); var names = k.Advanced ? New : Old; for (int i = 0; i < names.Length; i++) r.Add(Range("k" + i, names[i], k.Set[i] / 10.0, 0, !k.Advanced && i == 0 ? 359.9 : 100, .5, !k.Advanced && i == 0 ? "°" : " %", "que", "pon", "cual", i)); if (!k.Advanced) r.Add(Row(Btn("Margen estrecho", k.Set[4] == 1 ? "si" : "", "que", "margen"))); }
        r.Add(Text("El color del fondo se elige en ATEM Software Control.", "")); return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"); int n = int.Parse(v), k = N(q, "cual"); var now = Atem.KeyerOf(n); if (now == null) throw new DeckException(Atem.Connected ? "Este ATEM no tiene ese Key" : Atem.Status());
        if (what == "tipo") { Atem.KeyChroma(n); return "Preparado como croma"; }
        if (now.Kind != 1) throw new DeckException("Ese Key no está preparado como croma");
        if (what == "ver") Atem.Do("key:" + v); else if (what == "camara") Atem.KeyFill(n, N(q, "n")); else if (what == "margen") Atem.KeySet(n, 4, now.Set[4] == 1 ? 0 : 1);
        else if (what == "pon") Atem.KeySet(n, k, (int)Math.Round(Math.Max(0, Math.Min(!now.Advanced && k == 0 ? 359.9 : 100, F(q, "valor"))) * 10));
        else throw new DeckException("Orden desconocida"); return null;
    }
}

// 9. Fotos guardadas en el ATEM.
class StillsTool : Tool
{
    public override string Name { get { return "Fotos del ATEM"; } }
    static int Source(int player) { return 3010 + player * 10; }
    public override List<object> View(string v, string who)
    {
        var r = new List<object>(); if (!Atem.Connected) { r.Add(Text(Atem.Status(), "ojo")); return r; }
        var all = Atem.Stills(); var from = Atem.Sources();
        if (all.Count == 0) { r.Add(Text("El ATEM no tiene fotos guardadas. Se cargan con ATEM Software Control, en la pestaña Medios.", "ojo")); return r; }
        foreach (var p in Atem.Players())
        {
            int s = Source(p.Key); r.Add(Head("Reproductor " + (p.Key + 1)));
            if (from.Exists(x => x.Key == s)) r.Add(Row(Btn("Al aire", Atem.On("programa:" + s) ? "si" : "", "que", "aire", "n", p.Key), Btn("En previo", Atem.On("previo:" + s) ? "si" : "", "que", "previo", "n", p.Key)));
            for (int i = 0; i < all.Count; i += 2) r.Add(Row(all.Skip(i).Take(2).Select(x => Btn(x.Value, x.Key == p.Value ? "si" : "", "que", "pon", "n", p.Key, "foto", x.Key)).ToArray()));
        }
        return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"); int n = N(q, "n"); if (n < 0 || n > 3) throw new DeckException("Orden desconocida");
        if (what == "aire") Atem.Do("programa:" + Source(n)); else if (what == "previo") Atem.Do("previo:" + Source(n)); else if (what == "pon") Atem.PutStill(n, N(q, "foto")); else throw new DeckException("Orden desconocida"); return null;
    }
}

// 10. Cámaras robotizadas con VISCA por red. Valor: "udp|tcp\ndirección\nposición\nposición…".
class Ptz : Tool
{
    class Arm { public string Mode, Ip; public int Seq; public TcpClient Tcp; public DateTime Moved = DateTime.MaxValue; public readonly object Gate = new object(); }
    static readonly Dictionary<string, Arm> arms = new Dictionary<string, Arm>(); static readonly HashSet<string> saving = new HashSet<string>(); static readonly Dictionary<string, int> speeds = new Dictionary<string, int>(); static bool watching;
    public override string Name { get { return "Cámara robotizada"; } }
    static string[] Read(string v)
    {
        var p = v.Split('\n'); if (p.Length < 2 || p[0] != "udp" && p[0] != "tcp") throw new DeckException("elige cómo se conecta la cámara");
        if (p[1].Trim() == "") throw new DeckException("escribe la dirección de la cámara"); p[1] = Atem.Clean(p[1]);
        if (p.Length > 18 || p.Skip(2).Any(x => x.Trim() == "" || x.Length > 24)) throw new DeckException("puede haber 16 posiciones con nombres de 24 letras como mucho"); return p;
    }
    public override void Check(string v) { Read(v); }
    static Arm Of(string[] p) { lock (arms) { Arm a; string k = p[0] + p[1]; if (!arms.TryGetValue(k, out a)) arms[k] = a = new Arm { Mode = p[0], Ip = p[1] }; return a; } }
    static void Send(Arm a, params byte[] m)
    {
        lock (a.Gate) try
        {
            if (a.Mode == "udp")
            {
                var b = new byte[8 + m.Length]; b[0] = 1; b[3] = (byte)m.Length; a.Seq++; b[4] = (byte)(a.Seq >> 24); b[5] = (byte)(a.Seq >> 16); b[6] = (byte)(a.Seq >> 8); b[7] = (byte)a.Seq; m.CopyTo(b, 8);
                using (var u = new UdpClient()) u.Send(b, b.Length, a.Ip, 52381); return;
            }
            for (int i = 0; ; i++) try
            {
                if (a.Tcp == null) { var c = new TcpClient { NoDelay = true, SendTimeout = 1500 }; if (!c.ConnectAsync(a.Ip, 5678).Wait(1500)) { c.Close(); throw new IOException(); } a.Tcp = c; }
                var s = a.Tcp.GetStream(); var old = new byte[256]; while (s.DataAvailable) s.Read(old, 0, old.Length); s.Write(m, 0, m.Length); return;
            }
            catch (Exception) { if (a.Tcp != null) a.Tcp.Close(); a.Tcp = null; if (i > 0) throw; }
        }
        catch (Exception) { throw new DeckException("La cámara no responde en " + a.Ip); }
    }
    static void Halt(Arm a) { a.Moved = DateTime.MaxValue; Send(a, 0x81, 1, 6, 1, 1, 1, 3, 3, 0xff); Send(a, 0x81, 1, 4, 7, 0, 0xff); }
    // Si el teléfono se corta con un botón pulsado, la cámara no se queda girando.
    static void Watch()
    {
        lock (arms) { if (watching) return; watching = true; }
        new Thread(delegate() { while (true) { Thread.Sleep(200); List<Arm> l; lock (arms) l = arms.Values.ToList(); foreach (var a in l) if (a.Moved != DateTime.MaxValue && (DateTime.UtcNow - a.Moved).TotalSeconds > 1.2) try { Halt(a); } catch (DeckException) { } } }) { IsBackground = true }.Start();
    }
    static int Speed(string who) { int s; lock (arms) return speeds.TryGetValue(who, out s) ? s : 5; }
    public override List<object> View(string v, string who)
    {
        var p = Read(v); var r = new List<object>(); bool keep; lock (arms) keep = saving.Contains(who);
        if (keep) r.Add(Text("Toca la posición que quieres cambiar por la de ahora.", "ojo"));
        for (int i = 2; i < p.Length; i += 2) r.Add(Row(p.Skip(i).Take(2).Select((x, j) => Btn(x, keep ? "seguro" : "", "que", "va", "n", i - 2 + j)).ToArray()));
        if (p.Length > 2) r.Add(Row(Btn(keep ? "Cancelar" : "Guardar una posición", keep ? "si" : "", "que", "guardar"))); r.Add(Head("Mover")); r.Add(Pad());
        r.Add(Range("vel", "Velocidad", Speed(who), 1, 10, 1, "", "que", "velocidad")); r.Add(Row(Btn("Volver al centro", "", "que", "centro"))); return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        var p = Read(v); var a = Of(p); string what = Q(q, "que"); int n = N(q, "n"), s = Speed(who);
        if (what == "guardar") { lock (arms) if (!saving.Remove(who)) saving.Add(who); return null; }
        if (what == "velocidad") { lock (arms) speeds[who] = (int)Math.Max(1, Math.Min(10, F(q, "valor"))); return null; }
        if (what == "centro") { Send(a, 0x81, 1, 6, 4, 0xff); return null; }
        if (what == "para") { Halt(a); return null; }
        if (what == "va")
        {
            if (n < 0 || n + 2 >= p.Length) throw new DeckException("Esa posición no existe"); bool keep; lock (arms) keep = saving.Remove(who);
            Send(a, 0x81, 1, 4, 0x3f, (byte)(keep ? 1 : 2), (byte)(n + 1), 0xff); return keep ? "«" + p[n + 2] + "» guardada" : null;
        }
        if (what == "mueve")
        {
            int x = Math.Sign(F(q, "x")), y = Math.Sign(F(q, "y")), z = Math.Sign(F(q, "z")); Watch(); a.Moved = DateTime.UtcNow;
            if (z != 0) Send(a, 0x81, 1, 4, 7, (byte)((z > 0 ? 0x20 : 0x30) | Math.Min(7, s * 7 / 10)), 0xff);
            else Send(a, 0x81, 1, 6, 1, (byte)Math.Max(1, s * 24 / 10), (byte)Math.Max(1, s * 2), (byte)(x < 0 ? 1 : x > 0 ? 2 : 3), (byte)(y > 0 ? 1 : y < 0 ? 2 : 3), 0xff);
            return null;
        }
        throw new DeckException("Orden desconocida");
    }
}

// 11. Mensajes escritos del equipo: a todos, a dirección o a una persona.
class TeamChat : Tool
{
    class Msg { public int N; public string From, Name, To, ToName, Text, At; }
    static readonly object gate = new object(); static readonly List<Msg> list = new List<Msg>(); static readonly Dictionary<string, string> to = new Dictionary<string, string>(); static int n;
    public override string Name { get { return "Mensajes del equipo"; } }
    static string NameOf(string who) { return Crew.Called(who); }
    static bool Sees(Msg m, string who) { return m.To == "" || m.From == who || m.To == who || m.To == "dir" && Phones.Leads(who); }
    public override List<object> View(string v, string who)
    {
        var r = new List<object>(); string now; lock (gate) if (!to.TryGetValue(who, out now)) now = "";
        var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", "Todos"), new KeyValuePair<string, string>("dir", "Dirección") }; all.AddRange(Crew.People(who));
        if (!all.Exists(x => x.Key == now)) now = ""; r.Add(Head("Para")); for (int i = 0; i < all.Count; i += 3) r.Add(Row(all.Skip(i).Take(3).Select(x => Btn(x.Value, x.Key == now ? "si" : "", "que", "para", "a", x.Key)).ToArray()));
        r.Add(Field("texto", "Mensaje", "", 200, "Enviar", "que", "manda", "a", now)); r.Add(Head("Últimos mensajes"));
        lock (gate) { var mine = list.Where(m => Sees(m, who)).Reverse().Take(40).ToList(); if (mine.Count == 0) r.Add(Text("Todavía no hay ninguno.", "")); foreach (var m in mine) r.Add(Item(m.Text, (m.From == who ? "Tú" : m.Name) + (m.To == "" ? "" : " → " + (m.To == who ? "ti" : m.ToName)) + ", " + m.At, m.From == who ? "hecho" : "")); }
        return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"), a = Q(q, "a"), text = One(Q(q, "texto"), 200);
        string name = a == "" ? "Todos" : a == "dir" ? "Dirección" : Crew.People("").Where(x => x.Key == a).Select(x => x.Value).FirstOrDefault();
        if (name == null) throw new DeckException("Esa persona ya no está conectada");
        if (what == "para") { lock (gate) to[who] = a; return null; }
        if (what != "manda") throw new DeckException("Orden desconocida"); if (text == "") throw new DeckException("Escribe el mensaje"); string from = NameOf(who);
        lock (gate) { list.Add(new Msg { N = ++n, From = who, Name = from, To = a == "" || a == "dir" ? a : Crew.KeyOf(a), ToName = name, Text = text, At = DateTime.Now.ToString("HH:mm") }); if (list.Count > 200) list.RemoveAt(0); }
        return "Enviado";
    }
    // El último que le ha llegado a un teléfono, para avisarle en el puesto o en el intercom.
    public static object Last(string who) { lock (gate) { var m = list.LastOrDefault(x => x.From != who && Sees(x, who)); return m == null ? null : new Dictionary<string, object> { { "n", m.N }, { "quien", m.Name }, { "texto", m.Text } }; } }
}

// 12. Lista de comprobación que comparte todo el equipo. Valor: un punto por línea.
class CheckTool : Tool
{
    static readonly object gate = new object();
    public override string Name { get { return "Lista de comprobación"; } }
    static string[] Read(string v) { var l = v.Split('\n').Select(x => x.Trim()).Where(x => x != "").ToArray(); if (l.Length == 0) throw new DeckException("escribe los puntos de la lista"); if (l.Length > 60 || l.Any(x => x.Length > 100)) throw new DeckException("la lista puede tener 60 puntos de 100 letras como mucho"); return l; }
    public override void Check(string v) { Read(v); }
    static string K(string v) { return "lista-" + Program.Hash(v); }
    public override bool On(string v) { try { var l = Read(v); var d = Store.Get(K(v)); return l.All(x => d.ContainsKey(x)); } catch (DeckException) { return false; } }
    public override List<object> View(string v, string who)
    {
        var l = Read(v); var d = Store.Get(K(v)); var r = new List<object>(); int n = l.Count(x => d.ContainsKey(x));
        r.Add(Bar(n == l.Length ? "Todo listo" : "Hecho: " + n + " de " + l.Length, n * 100 / l.Length, ""));
        foreach (string x in l) r.Add(Item(x, Json.Str(d, x), d.ContainsKey(x) ? "hecho" : "", Btn(d.ContainsKey(x) ? "Hecho" : "Marcar", d.ContainsKey(x) ? "si" : "", "que", "marca", "cual", x, "si", !d.ContainsKey(x))));
        if (n > 0) r.Add(Row(Btn("Empezar de nuevo", "seguro", "que", "cero"))); return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"), x = Q(q, "cual"); if (what == "cero") { Store.Set(K(v), null); return null; }
        if (what != "marca" || Array.IndexOf(Read(v), x) < 0) throw new DeckException("Orden desconocida"); string name = Crew.Called(who);
        lock (gate) { var d = Store.Get(K(v)); if (Q(q, "si") == "True") d[x] = name + ", " + DateTime.Now.ToString("HH:mm"); else d.Remove(x); Store.Set(K(v), d); } return null;
    }
}

// 13. Plan de planos. Valor: una línea por plano, "cámara|qué se ve". Cada puesto ve el suyo y cuántos faltan para el siguiente.
class Shots : Tool
{
    static readonly object gate = new object(); static string of = ""; static List<string[]> plan; static int at = -1;
    public override string Name { get { return "Plan de planos"; } }
    static List<string[]> Read(string v)
    {
        var l = v.Split('\n').Where(x => x.Trim() != "").Select(x => x.Split(new[] { '|' }, 2)).ToList(); if (l.Count == 0) throw new DeckException("escribe al menos un plano");
        if (l.Count > 200 || l.Any(x => x.Length != 2 || x[0].Trim() == "" || x[0].Length > 40 || x[1].Trim() == "" || x[1].Length > 100)) throw new DeckException("cada plano necesita una cámara y una descripción de 100 letras como mucho"); foreach (var x in l) { x[0] = x[0].Trim(); x[1] = x[1].Trim(); } return l;
    }
    public override void Check(string v) { Read(v); }
    public override bool On(string v) { lock (gate) return at >= 0 && of == v; }
    static string Cam(string c) { int n; return int.TryParse(c, out n) ? "Cámara " + n : c; }
    public override List<object> View(string v, string who)
    {
        var l = Read(v); var r = new List<object>(); int now; lock (gate) now = of == v ? at : -1;
        r.Add(Text(now < 0 ? "Sin empezar" : l[now][1], "grande2")); r.Add(Text(now < 0 ? l.Count + " planos" : Cam(l[now][0]) + ". Plano " + (now + 1) + " de " + l.Count, "centro"));
        r.Add(Row(now < 0 ? Btn("Empezar", "va", "que", "ir", "n", 0) : now + 1 < l.Count ? Btn("Siguiente plano", "va", "que", "ir", "n", now + 1) : Btn("Es el último", "off")));
        if (now >= 0) r.Add(Row(Btn("Anterior", now > 0 ? "" : "off", "que", "ir", "n", now - 1), Btn("Terminar", "seguro", "que", "fin")));
        for (int i = 0; i < l.Count; i++) r.Add(Item((i + 1) + ". " + l[i][1], Cam(l[i][0]), i == now ? "aire" : i < now ? "hecho" : "", Btn("Ir", "", "que", "ir", "n", i))); return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"); int n = N(q, "n"); var l = Read(v);
        lock (gate) { if (what == "fin") at = -1; else if (what == "ir" && n >= 0 && n < l.Count) { of = v; plan = l; at = n; } else throw new DeckException("Orden desconocida"); } return null;
    }
    public static object For(string cam, string name)
    {
        lock (gate)
        {
            if (at < 0 || cam == "" || cam == "equipo") return null; Func<string[], bool> mine = x => x[0] == cam || "obs:" + x[0] == cam || string.Equals(x[0], name, StringComparison.OrdinalIgnoreCase);
            int next = plan.FindIndex(at + 1, x => mine(x)); return new Dictionary<string, object> { { "ahora", mine(plan[at]) ? plan[at][1] : "" }, { "sigue", next < 0 ? "" : plan[next][1] }, { "faltan", next < 0 ? -1 : next - at } };
        }
    }
}

// 15. Grabación del intercom, para repasar después. Se ve en todos los puestos mientras graba.
class Tape : Tool
{
    const int Rate = 24000; static readonly object gate = new object(); static FileStream file; static string name = ""; static DateTime began; static long done; static readonly Dictionary<int, Queue<short>> parts = new Dictionary<int, Queue<short>>();
    public override string Name { get { return "Grabar el intercom"; } }
    public static bool Now { get { lock (gate) return file != null; } }
    public override bool On(string v) { return Now; }
    static string Folder { get {
#if PRUEBA
        return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "intercom");
#else
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "MiDeck intercom");
#endif
    } }
    public override string Press(string v)
    {
        lock (gate)
        {
            if (file != null) { End(); return "Intercom guardado en Música, carpeta «MiDeck intercom»"; }
            try { Directory.CreateDirectory(Folder); name = "Intercom " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".wav"; file = new FileStream(Path.Combine(Folder, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read); file.Write(new byte[44], 0, 44); }
            catch (Exception) { if (file != null) file.Close(); file = null; throw new DeckException("No se puede guardar la grabación en la carpeta Música"); }
            began = DateTime.UtcNow; done = 0; parts.Clear(); var mine = file; new Thread(delegate() { Loop(mine); }) { IsBackground = true }.Start();
        }
        return "Grabando el intercom. Todos los puestos lo ven";
    }
    public static void Feed(int id, byte[] pcm)
    {
        lock (gate)
        {
            if (file == null) return; Queue<short> q; if (!parts.TryGetValue(id, out q)) parts[id] = q = new Queue<short>(); if (q.Count > Rate) return; // si se acumula más de un segundo, no se junta más
            for (int i = 0; i + 1 < pcm.Length; i += 2) q.Enqueue(BitConverter.ToInt16(pcm, i));
        }
    }
    // Junta las voces con un cuarto de segundo de margen, para que los trozos que llegan tarde quepan en su sitio.
    static void Mix(double late)
    {
        long want = (long)(((DateTime.UtcNow - began).TotalSeconds - late) * Rate); int n = (int)Math.Min(want - done, Rate * 5); if (n <= 0) return; var b = new byte[n * 2];
        for (int i = 0; i < n; i++) { int s = 0; foreach (var q in parts.Values) if (q.Count > 0) s += q.Dequeue(); short v = (short)Math.Max(-32768, Math.Min(32767, s)); b[i * 2] = (byte)v; b[i * 2 + 1] = (byte)(v >> 8); }
        file.Write(b, 0, b.Length); done += n;
    }
    static void Loop(FileStream mine)
    {
        while (true) { Thread.Sleep(100); lock (gate) { if (file != mine) return; try { Mix(.25); if (done > (long)Rate * 3600 * 10) { End(); return; } } catch (IOException e) { Program.Log("Grabación del intercom: " + e.Message); Macros.Tell("La grabación del intercom se ha parado: no se puede escribir en el disco"); End(); return; } } }
    }
    static void End()
    {
        try
        {
            try { Mix(0); } catch (IOException) { } long size = done * 2; file.Position = 0; var w = new BinaryWriter(file);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write((int)(36 + size)); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write((int)size); w.Flush();
        }
        catch (IOException) { } file.Close(); file = null;
    }
    public static void Finish() { lock (gate) if (file != null) End(); }
}

// 16. Retardo del sonido de cada fuente de OBS, para que la voz vaya con la imagen.
class Delays : Tool
{
    public override string Name { get { return "Voz e imagen"; } }
    protected override int Every { get { return 2000; } }
    public override List<object> View(string v, string who)
    {
        var r = new List<object>(); if (!Program.Obs.Connected) { r.Add(Text("OBS no está conectado", "ojo")); return r; }
        r.Add(Text("Si la voz se oye antes de que se muevan los labios, súbelo. Si se oye después, bájalo.", ""));
        foreach (string n in Program.Obs.Sounds())
        {
            int ms = Now(n); r.Add(Head(n + ": " + ms + " ms"));
            r.Add(Row(Btn("−50", "", "que", "mas", "cual", n, "n", -50), Btn("−10", "", "que", "mas", "cual", n, "n", -10), Btn("0", ms == 0 ? "si" : "", "que", "cero", "cual", n), Btn("+10", "", "que", "mas", "cual", n, "n", 10), Btn("+50", "", "que", "mas", "cual", n, "n", 50)));
        }
        return r;
    }
    static int Now(string n) { double ms; double.TryParse(Json.Str(Program.Obs.Call("GetInputAudioSyncOffset", true, "inputName", n), "inputAudioSyncOffset"), out ms); return (int)Math.Round(ms); }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"), n = Q(q, "cual"); if (what != "mas" && what != "cero") throw new DeckException("Orden desconocida"); int by = 0; if (what == "mas" && !int.TryParse(Q(q, "n"), out by)) throw new DeckException("Falta el valor");
        Program.Obs.Call("SetInputAudioSyncOffset", false, "inputName", n, "inputAudioSyncOffset", what == "cero" ? 0 : Math.Max(-950, Math.Min(5000, Now(n) + by))); return null;
    }
}

// 17. La música baja sola cuando alguien habla. Lo hace OBS con un compresor suyo, así que no gasta nada en MiDeck. Valor: "voz\nmúsica\nfuerza".
class Duck : Tool
{
    const string FilterName = "MiDeck: baja con la voz";
    public override string Name { get { return "Bajar la música al hablar"; } }
    public override bool Quick { get { return true; } }
    static string[] Read(string v) { var p = v.Split('\n'); if (p.Length != 3 || p[0] == "" || p[1] == "") throw new DeckException("elige la voz y la música de OBS"); if (p[0] == p[1]) throw new DeckException("la voz y la música tienen que ser fuentes distintas"); if (p[2] != "1" && p[2] != "2" && p[2] != "3") throw new DeckException("elige cuánto baja la música"); return p; }
    public override void Check(string v) { Read(v); }
    public static string Filter(string v) { var p = v.Split('\n'); return "filtro:" + (p.Length > 1 ? p[1] : "") + " \u2192 " + FilterName; }
    public override bool On(string v) { return Program.Obs.IsActive(Filter(v)); }
    public override string Press(string v)
    {
        var p = Read(v); int k = int.Parse(p[2]) - 1; var obs = Program.Obs; var old = obs.Call("GetSourceFilter", true, "sourceName", p[1], "filterName", FilterName);
        var set = new Dictionary<string, object> { { "sidechain_source", p[0] }, { "ratio", new[] { 3.0, 6.0, 14.0 }[k] }, { "threshold", new[] { -30.0, -36.0, -42.0 }[k] }, { "attack_time", 30 }, { "release_time", 700 }, { "output_gain", 0.0 } };
        if (old == null) { obs.Call("CreateSourceFilter", false, "sourceName", p[1], "filterName", FilterName, "filterKind", "compressor_filter", "filterSettings", set); return "La música bajará al hablar"; }
        bool on = Json.Str(old, "filterEnabled") != "True"; if (on) obs.Call("SetSourceFilterSettings", false, "sourceName", p[1], "filterName", FilterName, "filterSettings", set);
        obs.Call("SetSourceFilterEnabled", false, "sourceName", p[1], "filterName", FilterName, "filterEnabled", on); return on ? "La música bajará al hablar" : "La música ya no baja sola";
    }
}

// 19. Perfiles: juegos completos de botones. El que se deja se guarda entero en la carpeta «perfiles». Valor: nombre.
class Profiles : Tool
{
    static readonly string Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "perfiles"); static readonly string[] Parts = { "paginas", "automaticas", "graficos", "marca" };
    public override string Name { get { return "Cambiar de perfil"; } }
    static void Good(string n) { if (!System.Text.RegularExpressions.Regex.IsMatch(n, "^[\\p{L}\\p{N}][\\p{L}\\p{N} _-]{0,23}\\z") || n.EndsWith(" ") || System.Text.RegularExpressions.Regex.IsMatch(n, "^(con|prn|aux|nul|com\\d|lpt\\d)\\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) throw new DeckException("el nombre del perfil puede tener 24 letras, números o espacios"); }
    static string FileOf(string n) { Good(n); return Path.Combine(Dir, n + ".json"); }
    public static string Current { get { string n = Json.Str(Program.Config, "perfil"); return n == "" ? "Principal" : n; } }
    public override void Check(string v) { if (v == "") throw new DeckException("elige un perfil"); Good(v); }
    public override bool On(string v) { return v == Current; }
    public static List<string> List()
    {
        var l = Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).ToList() : new List<string>();
        if (!l.Exists(x => string.Equals(x, Current, StringComparison.OrdinalIgnoreCase))) l.Add(Current); l.Sort(StringComparer.CurrentCultureIgnoreCase); return l;
    }
    // Textos de los perfiles guardados: los sonidos, las imágenes y los contadores que usan no se borran.
    public static IEnumerable<string> Texts() { if (!Directory.Exists(Dir)) yield break; foreach (string f in Directory.GetFiles(Dir, "*.json")) { string t = ""; try { t = File.ReadAllText(f, Encoding.UTF8); } catch (IOException) { } yield return t; } }
    static void Write(string file, Dictionary<string, object> d) { Directory.CreateDirectory(Dir); string tmp = file + ".tmp"; File.WriteAllText(tmp, Json.Write(d), new UTF8Encoding(false)); if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file); }
    static Dictionary<string, object> Pick(Dictionary<string, object> c) { var d = new Dictionary<string, object>(); foreach (string k in Parts) if (c.ContainsKey(k)) d[k] = c[k]; return d; }
    public static void Use(string name)
    {
        string to = FileOf(name); if (string.Equals(name, Current, StringComparison.OrdinalIgnoreCase)) return; if (!File.Exists(to)) throw new DeckException("El perfil «" + name + "» ya no existe");
        Dictionary<string, object> next; try { next = Json.Parse(File.ReadAllText(to, Encoding.UTF8)); } catch (Exception) { throw new DeckException("El perfil «" + name + "» no se puede leer"); }
        Program.Change(c => { Write(FileOf(Current), Pick(c)); foreach (string k in Parts) c.Remove(k); foreach (string k in Parts) if (next.ContainsKey(k)) c[k] = next[k]; c["perfil"] = Path.GetFileNameWithoutExtension(to); });
    }
    // El nuevo empieza como copia del actual, o con una sola página vacía. No cambia a él.
    public static void New(string name, bool copy)
    {
        name = name.Trim(); string f = FileOf(name); if (List().Exists(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase))) throw new DeckException("Ya hay un perfil con ese nombre"); if (List().Count >= 20) throw new DeckException("Puede haber 20 perfiles como mucho");
        Write(f, copy ? Pick(Program.Config) : new Dictionary<string, object> { { "paginas", new object[] { new Dictionary<string, object> { { "nombre", "General" }, { "botones", new object[] { new Dictionary<string, object> { { "texto", "Volver" }, { "icono", "atras" }, { "color", "#4da3ff" }, { "tipo", "perfil" }, { "valor", Current } } } } } } } });
    }
    public static void Remove(string name) { if (string.Equals(name, Current, StringComparison.OrdinalIgnoreCase)) throw new DeckException("No se puede eliminar el perfil que estás usando"); string f = FileOf(name); if (!File.Exists(f)) return; string old = f + ".borrado"; File.Delete(old); File.Move(f, old); }
    public override string Press(string v) { if (v == Current) return "Ya estás en «" + v + "»"; Use(v); return "Perfil «" + v + "»"; }
}

// 20. Buscador de programas y archivos del PC. Solo mira los programas instalados y las carpetas personales, y nunca abre desde el teléfono un archivo que ejecute algo.
class Finder : Tool
{
    class Hit { public string Name, Where, Path, Id, Plain; public bool App; public DateTime Date; }
    static readonly object gate = new object(); static List<Hit> index; static DateTime built; static bool busy; static readonly Dictionary<string, string> asked = new Dictionary<string, string>();
    static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp", ".scr", ".reg", ".hta", ".cpl", ".msc", ".jar", ".pif", ".lnk", ".url", ".application", ".appref-ms", ".chm", ".inf", ".dll", ".sys", ".iso", ".img", ".vhd", ".vhdx", ".py", ".pyw", ".rdp", ".settingcontent-ms", ".tmp", ".ini" };
    public static volatile string Opened = "";
    public override string Name { get { return "Buscar en el PC"; } }
    static string Plain(string s) { var b = new StringBuilder(); foreach (char c in s.Normalize(NormalizationForm.FormD)) if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c)); return b.ToString(); }
    static void Build()
    {
        lock (gate) { if (busy || index != null && (DateTime.UtcNow - built).TotalMinutes < 5) return; busy = true; }
        new Thread(delegate()
        {
            var l = new List<Hit>();
            try
            {
#if PRUEBA
                var roots = new[] { System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "buscar") };
#else
                foreach (Dictionary<string, object> a in Apps.List()) l.Add(Make(Json.Str(a, "nombre"), "Programa", Json.Str(a, "valor"), true, DateTime.MaxValue));
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                var roots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Desktop), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), System.IO.Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
#endif
                foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase)) if (root != "" && Directory.Exists(root)) Walk(root, System.IO.Path.GetFileName(root), 0, l);
            }
            catch (Exception e) { Program.Log("Buscador: " + e.Message); }
            lock (gate) { index = l; built = DateTime.UtcNow; busy = false; }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
    }
    static Hit Make(string name, string where, string path, bool app, DateTime date) { return new Hit { Name = name, Where = where, Path = path, App = app, Date = date, Id = Program.Hash(path), Plain = Plain(name) }; }
    static void Walk(string dir, string shown, int deep, List<Hit> l)
    {
        if (deep > 8 || l.Count > 60000) return; FileSystemInfo[] all; try { all = new DirectoryInfo(dir).GetFileSystemInfos(); } catch (Exception) { return; }
        foreach (var f in all)
        {
            if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || f.Name.StartsWith(".")) continue; bool folder = (f.Attributes & FileAttributes.Directory) != 0;
            if (folder) { if ((f.Attributes & FileAttributes.ReparsePoint) != 0 || f.Name == "node_modules") continue; l.Add(Make(f.Name, "Carpeta en " + shown, f.FullName, false, f.LastWriteTimeUtc)); Walk(f.FullName, shown + " › " + f.Name, deep + 1, l); }
            else if (!Never.Contains(f.Extension)) l.Add(Make(f.Name, shown, f.FullName, false, f.LastWriteTimeUtc));
        }
    }
    static List<Hit> Search(string what)
    {
        var w = Plain(what).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (w.Length == 0) return new List<Hit>(); List<Hit> l; lock (gate) l = index; if (l == null) return new List<Hit>();
        return l.Where(h => w.All(x => h.Plain.Contains(x))).OrderByDescending(h => h.Plain.StartsWith(w[0])).ThenByDescending(h => h.App).ThenByDescending(h => h.Date).Take(30).ToList();
    }
    public override List<object> View(string v, string who)
    {
        Build(); var r = new List<object>(); string what; bool ready; lock (gate) { asked.TryGetValue(who, out what); ready = index != null; } what = what ?? "";
        r.Add(Field("texto", "Qué buscas", what, 60, "Buscar", "que", "busca")); if (!ready) r.Add(Text("Preparando la lista de archivos…", "ojo"));
        if (what == "") { r.Add(Text("Busca en tus programas y en Escritorio, Documentos, Descargas, Vídeos, Música e Imágenes. Lo que toques se abre en el PC.", "")); return r; }
        var l = Search(what); if (ready && l.Count == 0) r.Add(Text("No hay nada con ese nombre.", "")); foreach (var h in l) r.Add(Item(h.Name, h.Where, "", Btn("Abrir", "", "que", "abre", "cual", h.Id))); return r;
    }
    public override string Do(string v, Dictionary<string, object> q, string who)
    {
        string what = Q(q, "que"); if (what == "busca") { lock (gate) { asked[who] = One(Q(q, "texto"), 60); if (asked.Count > 200) asked.Clear(); } return null; }
        if (what != "abre") throw new DeckException("Orden desconocida"); List<Hit> l; lock (gate) l = index; string id = Q(q, "cual"); var h = l == null ? null : l.Find(x => x.Id == id); if (h == null) throw new DeckException("Ese archivo ya no está. Búscalo otra vez");
#if PRUEBA
        File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "abierto.txt"), h.Path);
#else
        try { using (Process.Start(new ProcessStartInfo(h.Path) { UseShellExecute = true })) { } } catch (Exception) { throw new DeckException("No se pudo abrir «" + h.Name + "»"); }
#endif
        return "Abierto en el PC: " + h.Name;
    }
}

// MiDeck en inglés. Las páginas se traducen aquí antes de enviarlas, así el teléfono no tiene que hacer nada.
// ingles.txt lleva en cada línea el texto en español y en inglés, separados por un tabulador, tal como están escritos en el código.
static class Lang
{
    static readonly object gate = new object(); static Dictionary<string, string> raw, live; static KeyValuePair<string, string>[] parts;
    static readonly Dictionary<string, string> known = new Dictionary<string, string>();
    static readonly RX.Regex Label = new RX.Regex(@"^([^|]+)(\|[a-z]+\|.*)$", RX.RegexOptions.Singleline), Between = new RX.Regex(@"(^|>)([^<>]+)(?=<|$)"), Attr = new RX.Regex("((?:placeholder|title|aria-label|alt)=)([\"'])(.*?)\\2"), Space = new RX.Regex(@"\s+"), Several = new RX.Regex(@"\p{L}+[^\p{L}]+\p{L}");
    // La página que ve el público y los gráficos de OBS van en el idioma elegido en el editor.
    public static bool Pc { get { return Json.Str(Store.Get("idioma"), "ingles") == "True"; } }
    public static void Choose(bool english) { if (Pc != english) Store.Set("idioma", new Dictionary<string, object> { { "ingles", english } }); }

    static void Load()
    {
        lock (gate)
        {
            if (raw != null) return;
            var a = new Dictionary<string, string>(); var b = new Dictionary<string, string>();
            using (var s = typeof(Lang).Assembly.GetManifestResourceStream("ingles.txt"))
                if (s != null) using (var r = new StreamReader(s, Encoding.UTF8))
                    for (string l; (l = r.ReadLine()) != null;) { int t = l.IndexOf('\t'); if (t < 1) continue; if (l[0] == '@') { b[Plain(l.Substring(1, t - 1))] = Plain(l.Substring(t + 1)); continue; } a[l.Substring(0, t)] = l.Substring(t + 1); b[Plain(l.Substring(0, t))] = Plain(l.Substring(t + 1)); } // con @ delante, solo en los mensajes del PC
            parts = b.Where(x => x.Key.Length > 3).OrderByDescending(x => x.Key.Length).ToArray(); live = b; raw = a;
        }
    }
    static string Plain(string s) { return s.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\"); }

    // Un texto del código, con sus espacios de los lados. null si no hay traducción.
    static string Find(string s)
    {
        string t = s.Trim(); if (t == "") return null; string v;
        if (raw.TryGetValue(t, out v)) return s.Substring(0, s.IndexOf(t, StringComparison.Ordinal)) + v + s.Substring(s.IndexOf(t, StringComparison.Ordinal) + t.Length);
        var m = Label.Match(s); if (!m.Success) return null;
        string tail = m.Groups[2].Value, name = Find(m.Groups[1].Value); int k = tail.IndexOf("|mensaje:", StringComparison.Ordinal);
        if (k >= 0) { string say = Find(tail.Substring(k + 9)); if (say != null) tail = tail.Substring(0, k + 9) + say; }
        return name == null && tail == m.Groups[2].Value ? null : (name ?? m.Groups[1].Value) + tail;
    }
    static string Literal(string s, char quote)
    {
        string v = s.IndexOf('<') < 0 ? Find(s) : Marks(s); if (v == null) return s;
        return quote == '\'' ? RX.Regex.Replace(v, @"(?<!\\)'", "\\'") : quote == '"' ? RX.Regex.Replace(v, "(?<!\\\\)\"", "\\\"") : v;
    }
    static string Marks(string s)
    {
        s = Attr.Replace(s, m => { string v = Find(m.Groups[3].Value); return v == null ? m.Value : m.Groups[1].Value + m.Groups[2].Value + v.Replace("'", m.Groups[2].Value == "'" ? "&#39;" : "'") + m.Groups[2].Value; });
        return Between.Replace(s, m => { string t = m.Groups[2].Value, v = Find(t) ?? Find(Space.Replace(t, " ")); return v == null ? m.Value : m.Groups[1].Value + v; });
    }

    public static string Page(string html)
    {
        Load(); var o = new StringBuilder(html.Length + 4096); int at = 0;
        while (at < html.Length)
        {
            int a = html.IndexOf("<script>", at, StringComparison.Ordinal), c = html.IndexOf("<style", at, StringComparison.Ordinal);
            if (c >= 0 && (a < 0 || c < a)) { int e = html.IndexOf("</style>", c, StringComparison.Ordinal) + 8; o.Append(Marks(html.Substring(at, c - at))).Append(html, c, e - c); at = e; continue; }
            if (a < 0) { o.Append(Marks(html.Substring(at))); break; }
            int z = html.IndexOf("</script>", a, StringComparison.Ordinal); if (z < 0) z = html.Length;
            o.Append(Marks(html.Substring(at, a - at))).Append("<script>").Append(Script(html.Substring(a + 8, z - a - 8))); at = z;
        }
        return o.Replace("lang=\"es\"", "lang=\"en\"").Replace("lang='es'", "lang='en'").ToString();
    }

    // Recorre el código sin confundir textos, comentarios y expresiones regulares. Una línea con /*=*/ se deja como está.
    public static string Script(string js)
    {
        Load(); var o = new StringBuilder(js.Length + 4096); int i = 0, n = js.Length; var open = new Stack<int>();
        while (i < n)
        {
            char c = js[i], d = i + 1 < n ? js[i + 1] : ' '; int j = i + 1;
            if (c == '/' && d == '/') { while (j < n && js[j] != '\n') j++; }
            else if (c == '/' && d == '*')
            {
                j = js.IndexOf("*/", i + 2, StringComparison.Ordinal) + 2;
                if (j - i == 5 && js[i + 2] == '=') while (j < n && js[j] != '\n') j++;
            }
            else if (c == '/' && Starts(js, i)) { for (bool set = false; j < n && (js[j] != '/' || set) && js[j] != '\n'; j++) if (js[j] == '\\') j++; else if (js[j] == '[') set = true; else if (js[j] == ']') set = false; j++; }
            else if (c == '\'' || c == '"')
            {
                while (js[j] != c) { if (js[j] == '\\') j++; j++; }
                string s = js.Substring(i + 1, j - i - 1); o.Append(c).Append(s == "es" ? "en" : Literal(s, c)).Append(c); i = j + 1; continue;
            }
            else if (c == '`' || (c == '}' && open.Count > 0 && open.Peek() == 0))
            {
                if (c == '}') open.Pop();
                while (js[j] != '`' && !(js[j] == '$' && js[j + 1] == '{')) { if (js[j] == '\\') j++; j++; }
                o.Append(c).Append(Literal(js.Substring(i + 1, j - i - 1), '`')); if (js[j] == '`') { o.Append('`'); i = j + 1; } else { open.Push(0); o.Append("${"); i = j + 2; }
                continue;
            }
            else if (open.Count > 0 && c == '{') open.Push(open.Pop() + 1);
            else if (open.Count > 0 && c == '}') open.Push(open.Pop() - 1);
            o.Append(js, i, j - i); i = j;
        }
        return o.ToString();
    }
    static bool Starts(string js, int i)
    {
        int k = i - 1; while (k >= 0 && char.IsWhiteSpace(js[k])) k--;
        return k < 0 || "(,=:[!&|?{};>".IndexOf(js[k]) >= 0 || (k > 5 && string.CompareOrdinal(js, k - 5, "return", 0, 6) == 0);
    }

    // Un mensaje ya montado, como «Quedan 5 segundos». all: traducir también sus trozos.
    public static string Say(string s, bool all)
    {
        Load(); string v; if (live.TryGetValue(s, out v)) return v;
        lock (known) if (known.TryGetValue(s + (all ? "\n1" : "\n0"), out v)) return v;
        string t = s.Trim(), r = s; string x; if (t != s && live.TryGetValue(t, out x)) r = s.Replace(t, x);
        else
        {
            var got = new List<string>();
            foreach (var p in parts)
            {
                bool words = Several.IsMatch(p.Key); if (!all && !words) continue;
                for (int i = 0; (i = r.IndexOf(p.Key, i, StringComparison.Ordinal)) >= 0; i++)
                {
                    int e = i + p.Key.Length; if ((i > 0 && char.IsLetter(p.Key[0]) && char.IsLetterOrDigit(r[i - 1])) || (e < r.Length && char.IsLetter(p.Key[p.Key.Length - 1]) && char.IsLetterOrDigit(r[e]))) continue;
                    if (!words && p.Key[p.Key.Length - 1] != ':' && !(i > 1 && r[i - 1] == ' ' && char.IsDigit(r[i - 2])) && !(e + 1 < r.Length && (r[e] == ':' || (r[e] == ' ' && (r[e + 1] == '«' || char.IsDigit(r[e + 1])))))) continue;
                    r = r.Substring(0, i) + "\u0001" + (char)(0xE000 + got.Count) + "\u0001" + r.Substring(e); got.Add(p.Value);
                }
            }
            if (got.Count > 0) { r = RX.Regex.Replace(r, "\u0001(.)\u0001", m => got[m.Groups[1].Value[0] - 0xE000]); r = RX.Regex.Replace(r.Replace('«', '“').Replace('»', '”'), @"(\d) de (\d)", "$1 of $2"); }
        }
        lock (known) { if (known.Count > 3000) known.Clear(); known[s + (all ? "\n1" : "\n0")] = r; }
        return r;
    }

    static readonly RX.Regex Told = new RX.Regex("(\"t\":\"[fm]\",)?\"(error|mensaje|aviso|avisos|fallo|haria|dice|arreglo|estado|texto|nombre|titulo|que|v|s|btn|obs)\":\"((?:[^\"\\\\]|\\\\.)*)\"");
    // Solo lo que se enseña: los nombres de escenas, fuentes y botones vuelven al PC y no se pueden tocar.
    public static string Answer(string path, string body)
    {
        if (body == null || body.Length == 0 || body[0] != '{') return body;
        bool util = path.StartsWith("/api/util/"), check = path == "/api/revisar" || path == "/api/editor/diagnostico" || path == "/api/editor/telefonos", state = path == "/api/estado", role = path == "/api/botones" && body.Contains("\"funcion\":\"") && !body.Contains("\"funcion\":\"\"");
        if (path == "/api/editor/config" || path == "/api/editor/sonido") return body.StartsWith("{\"error\"") ? Told.Replace(body, m => Put(m, true)) : body;
        return Told.Replace(body, m =>
        {
            string k = m.Groups[2].Value;
            if (m.Groups[1].Success && !m.Groups[3].Value.StartsWith("Hecho:")) return m.Value; // filas con lo que ha escrito cada persona
            if (k == "v" || k == "s" || k == "btn") return util ? Put(m, true) : m.Value;
            if (k == "titulo") return util && m.Value.IndexOf(' ') > 0 ? Put(m, false) : m.Value; // si no, es el nombre que tiene el botón
            if (k == "nombre") return check ? Put(m, false) : m.Value;
            if (k == "que" || k == "obs") return path == "/api/editor/telefonos" ? Put(m, false) : m.Value;
            if (k == "texto") return check || state || path == "/api/puesto" || role ? Put(m, check || state) : m.Value;
            return Put(m, true);
        });
    }
    static string Put(RX.Match m, bool all)
    {
        string s = m.Groups[3].Value; if (s == "") return m.Value; string plain;
        try { plain = s.IndexOf('\\') < 0 ? s : new JavaScriptSerializer().Deserialize<string>("\"" + s + "\""); } catch (Exception) { return m.Value; }
        string v = Say(plain, all); return v == plain ? m.Value : m.Groups[1].Value + "\"" + m.Groups[2].Value + "\":" + Json.Write(v);
    }
}
