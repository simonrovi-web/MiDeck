// Instalador y desinstalador de MiDeck. Se compila con CrearInstalador.cmd, que mete dentro todos los archivos.
// Instala solo para el usuario actual, así que no pide permisos de administrador.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;
using Dr = System.Drawing;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Instalador de MiDeck")]
[assembly: AssemblyProduct("MiDeck")]
[assembly: AssemblyVersion("9.0.0.0")]
[assembly: AssemblyFileVersion("9.0.0.0")]

static class Setup
{
    public const string Version = "9.0.0";
#if PRUEBA
    const string Id = "MiDeck prueba"; // para probar sin tocar una instalación real
#else
    const string Id = "MiDeck";
#endif
    const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    const string UninstallKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + Id;
    const string Uninstaller = "Desinstalar.exe", Res = "app/", New = ".nuevo";
    // Datos del usuario: nunca se sobrescriben y solo se borran si lo pide.
    static readonly string[] Data = { "config.json", "pin.txt", "config.respaldo.json", "telefonos.json", "seguro.pfx", "graficos.txt", "notas.json", "youtube.json", "contadores.json", "capitulos.json", "informes.json", "marcador.json", "obs.json", "atem.json", "usos.json", "herramientas.json", "registro.txt", "registro.anterior.txt" };
    static readonly string[] Folders = { "imagenes", "sonidos", "contadores", "copias", "perfiles" };

    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Id);
    static readonly string Exe = Path.Combine(Dir, "MiDeck.exe");
    static readonly string DesktopLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Id + ".lnk");
    static readonly string MenuLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Id + ".lnk");

    public static bool Installed { get { return File.Exists(Exe); } }
    public static bool HasData { get { return File.Exists(Path.Combine(Dir, "config.json")); } }
    public static bool HasDesktopLink { get { return File.Exists(DesktopLink); } }

    static string RunValue()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k == null ? null : k.GetValue(Id) as string;
    }
    public static bool AutoStart { get { return RunValue() != null; } }

    static bool Same(string a, string b)
    {
        return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }

    // Copias de MiDeck abiertas en esta sesión de Windows. La ruta queda vacía si Windows no deja verla.
    static List<KeyValuePair<Process, string>> Running()
    {
        var list = new List<KeyValuePair<Process, string>>();
        int session = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcessesByName("MiDeck"))
        {
            string path = "";
            try { if (p.SessionId != session) continue; path = p.MainModule.FileName; } catch (Exception) { }
#if PRUEBA
            if (path.IndexOf("prueba", StringComparison.OrdinalIgnoreCase) < 0) continue;
#endif
            list.Add(new KeyValuePair<Process, string>(p, path));
        }
        return list;
    }

    // Carpeta de la copia sin instalar abierta más recientemente, para traer sus botones.
    public static string FindPortable()
    {
        string best = null;
        DateTime newest = DateTime.MinValue;
        foreach (var r in Running())
        {
            if (r.Value == "") continue;
            string d = Path.GetDirectoryName(r.Value), c = Path.Combine(d, "config.json");
            if (Same(d, Dir) || !File.Exists(c) || !File.Exists(Path.Combine(d, "pin.txt"))) continue;
            DateTime t;
            try { t = r.Key.StartTime; } catch (Exception) { continue; }
            if (best == null || t > newest) { best = d; newest = t; }
        }
        return best;
    }

    static void CloseAll()
    {
        foreach (var r in Running())
        {
            try { r.Key.Kill(); if (r.Key.WaitForExit(5000)) continue; }
            catch (InvalidOperationException) { continue; } // ya se había cerrado
            catch (System.ComponentModel.Win32Exception) { }
            throw new IOException("No se pudo cerrar MiDeck. Ciérralo desde su icono junto al reloj y vuelve a intentarlo.");
        }
    }

    public static void Install(string import, bool desktop, bool auto)
    {
        Directory.CreateDirectory(Dir);
        var asm = Assembly.GetExecutingAssembly();
        var files = new List<string>();
        long size = 0;
        try
        {
            // Primero se copia todo con otro nombre: si falla, lo que ya había sigue intacto.
            foreach (string res in asm.GetManifestResourceNames())
            {
                if (!res.StartsWith(Res)) continue;
                string name = res.Substring(Res.Length);
                using (var from = asm.GetManifestResourceStream(res))
                using (var to = File.Create(Path.Combine(Dir, name + New))) { from.CopyTo(to); size += to.Length; }
                files.Add(name);
            }
            var self = File.ReadAllBytes(WF.Application.ExecutablePath);
            File.WriteAllBytes(Path.Combine(Dir, Uninstaller + New), self);
            size += self.Length;
            files.Add(Uninstaller);

            CloseAll();
            if (import != null && !HasData)
            {
                foreach (string d in Data)
                    if (File.Exists(Path.Combine(import, d))) File.Copy(Path.Combine(import, d), Path.Combine(Dir, d), true);
                foreach (string folder in Folders)
                {
                    string own = Path.Combine(import, folder);
                    if (!Directory.Exists(own)) continue;
                    Directory.CreateDirectory(Path.Combine(Dir, folder));
                    foreach (string f in Directory.GetFiles(own)) if (Mine(f)) File.Copy(f, Path.Combine(Dir, folder, Path.GetFileName(f)), true);
                }
            }
            foreach (string name in files)
            {
                string to = Path.Combine(Dir, name);
                if (Array.IndexOf(Data, name) >= 0 && File.Exists(to)) continue;
                File.Delete(to);
                File.Move(to + New, to);
            }
        }
        finally
        {
            foreach (string f in Directory.GetFiles(Dir, "*" + New)) try { File.Delete(f); } catch (Exception) { }
        }

        Link(MenuLink);
        if (desktop) Link(DesktopLink); else File.Delete(DesktopLink);
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            if (auto) k.SetValue(Id, "\"" + Exe + "\" --oculto"); else k.DeleteValue(Id, false);
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            string un = "\"" + Path.Combine(Dir, Uninstaller) + "\" --desinstalar";
            k.SetValue("DisplayName", Id);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("DisplayIcon", Exe);
            k.SetValue("Publisher", "simonrovi-web");
            k.SetValue("URLInfoAbout", "https://github.com/simonrovi-web/MiDeck");
            k.SetValue("InstallLocation", Dir);
            k.SetValue("UninstallString", un);
            k.SetValue("QuietUninstallString", un + " --silencioso");
            k.SetValue("EstimatedSize", (int)(size / 1024));
            k.SetValue("NoModify", 1);
            k.SetValue("NoRepair", 1);
        }
    }

    public static void Launch()
    {
        Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = Dir, UseShellExecute = false });
    }

    // Archivos guardados por MiDeck: imágenes y sonidos, con una huella de 16 cifras por nombre, y contadores para OBS.
    static bool Mine(string f) { return System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), "^([0-9a-f]{16}\\.(png|mp3|wav|wma)|contador-[0-9a-z]{6,12}\\.txt|\\d{4}-\\d\\d-\\d\\d\\.json)\\z"); }

    public static void Uninstall(bool data)
    {
        CloseAll();
        // Se borran solo los archivos de MiDeck, por si alguien guardó otra cosa en la carpeta.
        foreach (string res in Assembly.GetExecutingAssembly().GetManifestResourceNames())
        {
            string name = res.StartsWith(Res) ? res.Substring(Res.Length) : null;
            if (name != null && Array.IndexOf(Data, name) < 0) Remove(Path.Combine(Dir, name));
        }
        if (data)
        {
            foreach (string d in Data) Remove(Path.Combine(Dir, d));
            foreach (string folder in Folders)
            {
                string own = Path.Combine(Dir, folder);
                if (!Directory.Exists(own)) continue;
                foreach (string f in Directory.GetFiles(own)) if (Mine(f)) Remove(f);
                if (Directory.GetFileSystemEntries(own).Length == 0) Directory.Delete(own);
            }
        }
        File.Delete(MenuLink);
        File.Delete(DesktopLink);
        string run = RunValue();
        if (run != null && run.IndexOf(Exe, StringComparison.OrdinalIgnoreCase) >= 0)
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) k.DeleteValue(Id, false);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);

        // Un programa no puede borrarse a sí mismo mientras está abierto: lo termina la consola.
        // rmdir sin /s solo quita la carpeta si ha quedado vacía.
        string un = Path.Combine(Dir, Uninstaller);
        if (File.Exists(un))
            Process.Start(new ProcessStartInfo("cmd.exe", "/d /c \"ping -n 4 128.0.0.1 >nul & del \"" + un + "\" & rmdir \"" + Dir + "\"\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    static void Remove(string f) { if (File.Exists(f)) File.Delete(f); }

    static void Link(string file)
    {
        var link = (IShellLink)new ShellLink();
        link.SetPath(Exe);
        link.SetWorkingDirectory(Dir);
        link.SetDescription("Panel de botones en el teléfono");
        ((IPersistFile)link).Save(file, true);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLink
    {
        void GetPath(); void GetIDList(); void SetIDList(); void GetDescription();
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetWorkingDirectory();
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetArguments(); void SetArguments(); void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd();
        void GetIconLocation(); void SetIconLocation(); void SetRelativePath(); void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] args)
    {
        bool quiet = Array.IndexOf(args, "--silencioso") >= 0;
        bool remove = Array.IndexOf(args, "--desinstalar") >= 0
            || string.Equals(Path.GetFileName(WF.Application.ExecutablePath), Uninstaller, StringComparison.OrdinalIgnoreCase);
        SetProcessDPIAware();
        WF.Application.EnableVisualStyles();
        WF.Application.SetCompatibleTextRenderingDefault(false);
        if (quiet)
        {
            try
            {
                if (remove) Uninstall(false);
                else { Install(FindPortable(), !Installed || HasDesktopLink, AutoStart); Launch(); }
                return 0;
            }
            catch (Exception) { return 1; }
        }
        var w = new SetupWindow(remove);
#if PRUEBA
        int shot = Array.IndexOf(args, "--captura");
        if (shot >= 0)
        {
            w.Shown += delegate
            {
                w.Refresh();
                using (var b = new Dr.Bitmap(w.Width, w.Height)) { w.DrawToBitmap(b, new Dr.Rectangle(0, 0, w.Width, w.Height)); b.Save(args[shot + 1]); }
                w.Close();
            };
        }
#endif
        WF.Application.Run(w);
        return w.Done ? 0 : 1;
    }
}

class SetupWindow : WF.Form
{
    static readonly Dr.Color Soft = Dr.Color.FromArgb(169, 174, 184);
    readonly WF.FlowLayoutPanel box = new WF.FlowLayoutPanel { FlowDirection = WF.FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new WF.Padding(24, 20, 24, 20) };
    public bool Done;

    public SetupWindow(bool remove)
    {
        Text = remove ? "Desinstalar MiDeck" : "Instalar MiDeck";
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
        Controls.Add(box);
        if (remove) BuildRemove(); else BuildInstall();
    }

    void BuildInstall()
    {
        bool update = Setup.Installed;
        string portable = Setup.HasData ? null : Setup.FindPortable();
        Title(update ? "Actualizar a MiDeck " + Setup.Version : "Instalar MiDeck " + Setup.Version);
        Para(Setup.HasData ? "Se conservan tus botones y tu PIN." : "Se instala solo para tu usuario, sin permisos de administrador.");
        WF.CheckBox import = null;
        if (portable != null)
        {
            import = Check("Traer los botones y el PIN de la copia que estás usando", true);
            Para(portable);
        }
        var desktop = Check("Crear un acceso directo en el escritorio", !update || Setup.HasDesktopLink);
        var auto = Check("Iniciar con Windows", Setup.AutoStart);
        Para("Si MiDeck está abierto, se cerrará y volverá a abrirse.");
        Buttons(update ? "Actualizar" : "Instalar", delegate
        {
            Setup.Install(import != null && import.Checked ? portable : null, desktop.Checked, auto.Checked);
            Setup.Launch();
        });
    }

    void BuildRemove()
    {
        Title("Desinstalar MiDeck");
        Para("Se quitarán el programa, sus accesos directos y el inicio con Windows.");
        var data = Check("Borrar también mis botones y mi PIN", false);
        Buttons("Desinstalar", delegate { Setup.Uninstall(data.Checked); });
    }

    void Title(string t) { box.Controls.Add(new WF.Label { Text = t, AutoSize = true, Font = new Dr.Font("Segoe UI Semibold", 15f), Margin = new WF.Padding(0, 0, 0, 4) }); }

    void Para(string t) { box.Controls.Add(new WF.Label { Text = t, AutoSize = true, UseMnemonic = false, MaximumSize = new Dr.Size(WF.TextRenderer.MeasureText("n", Font).Width * 48, 0), ForeColor = Soft, Margin = new WF.Padding(0, 0, 0, 14) }); }

    WF.CheckBox Check(string t, bool on)
    {
        var c = new WF.CheckBox { Text = t, Checked = on, AutoSize = true, Margin = new WF.Padding(0, 0, 0, 8) };
        box.Controls.Add(c);
        return c;
    }

    void Buttons(string main, Action work)
    {
        var row = new WF.FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new WF.Padding(0, 4, 0, 0) };
        var ok = Btn(main, true);
        var cancel = Btn("Cancelar", false);
        ok.Click += delegate
        {
            box.Enabled = false;
            UseWaitCursor = true;
            Refresh();
            try { work(); Done = true; Close(); }
            catch (Exception e)
            {
                UseWaitCursor = false;
                box.Enabled = true;
                WF.MessageBox.Show(this, "No se pudo completar.\n\n" + e.Message, Text, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Warning);
            }
        };
        cancel.Click += delegate { Close(); };
        row.Controls.Add(ok);
        row.Controls.Add(cancel);
        box.Controls.Add(row);
        AcceptButton = ok;
        CancelButton = cancel;
        ActiveControl = ok;
    }

    static WF.Button Btn(string t, bool main)
    {
        var b = new WF.Button { Text = t, AutoSize = true, FlatStyle = WF.FlatStyle.Flat, Padding = new WF.Padding(8, 4, 8, 4), Margin = new WF.Padding(0, 0, 8, 0),
            BackColor = main ? Dr.Color.FromArgb(62, 207, 142) : Dr.Color.FromArgb(42, 46, 54), ForeColor = main ? Dr.Color.FromArgb(4, 21, 13) : Dr.Color.FromArgb(242, 243, 245) };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }
}
