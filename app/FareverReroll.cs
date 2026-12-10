// Mafiia Farever Helper - panel de escritorio (WPF, .NET Framework 4.8, C# 5)
// Lanza bot/bucle.py en segundo plano y muestra su estado (bot/estado_bot.json,
// bot/intentos.jsonl, bot/bucle.log). Los objetivos se guardan en bot/objetivos.json.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

[assembly: System.Reflection.AssemblyTitle("Mafiia Farever Helper")]
[assembly: System.Reflection.AssemblyProduct("Mafiia Farever Helper")]
[assembly: System.Reflection.AssemblyDescription("Mafiia Farever Helper")]
// .NET 4.8: activa el escalado por monitor de WPF (con app.manifest PerMonitorV2)
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace FareverReroll
{
    public static class Programa
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show(e.Exception.ToString(), "Mafiia Farever Helper - error", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            try { app.Run(new Ventana()); }
            catch (Exception e) { MessageBox.Show(e.ToString(), "Mafiia Farever Helper - error"); }
        }
    }

    // ------------------------------------------------------------ JSON
    static class J
    {
        public static readonly JavaScriptSerializer Ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static object Parse(string s) { try { return Ser.DeserializeObject(s); } catch { return null; } }
        public static object Leer(string ruta)
        {
            // si otra instancia lo esta reescribiendo justo ahora, se reintenta un momento
            for (int i = 0; i < 8; i++)
            {
                try
                {
                    if (!File.Exists(ruta)) { if (!File.Exists(ruta + ".tmp")) return null; }
                    else { var o = Parse(File.ReadAllText(ruta, Encoding.UTF8)); if (o != null) return o; }
                }
                catch { }
                Thread.Sleep(40);
            }
            return null;
        }
        public static void Escribir(string ruta, object o)
        {
            var tmp = ruta + ".tmp";
            File.WriteAllText(tmp, Ser.Serialize(o), new UTF8Encoding(false));
            if (File.Exists(ruta)) File.Replace(tmp, ruta, null); else File.Move(tmp, ruta);
        }
        public static object G(object o, string k)
        {
            var d = o as Dictionary<string, object>; object v;
            return d != null && d.TryGetValue(k, out v) ? v : null;
        }
        public static string S(object o, string k)
        {
            var v = G(o, k); return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        public static double D(object o, string k, double def)
        {
            var v = G(o, k); if (v == null) return def;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return def; }
        }
        public static bool B(object o, string k)
        {
            var v = G(o, k); return v is bool && (bool)v;
        }
        public static object[] A(object o, string k)
        {
            var v = G(o, k);
            var a = v as object[]; if (a != null) return a;
            var l = v as System.Collections.ArrayList; if (l != null) return l.ToArray();
            return new object[0];
        }
    }

    // ------------------------------------------------------------ Modelo
    class Pieza
    {
        public string Id, Nombre, Tipo, Faccion, Categoria, Afinidad, Rareza;
        public bool Prismatic;
        public List<string> Clases = new List<string>(), Bonus = new List<string>();
        public List<KeyValuePair<string, double>> Rarezas = new List<KeyValuePair<string, double>>();
        // stats calculados con la formula del juego (generar_catalogo.py)
        public List<KeyValuePair<string, int>> Stats = new List<KeyValuePair<string, int>>(), StatsFlawless = new List<KeyValuePair<string, int>>();
        public Dictionary<string, int> BonusVal = new Dictionary<string, int>(), BonusValFlawless = new Dictionary<string, int>();
        public bool EsArma { get { return Categoria == "arma"; } }
        // probabilidad de que salga con rareza >= minima
        public double ProbRareza(string minima)
        {
            if (string.IsNullOrEmpty(minima) || Rarezas.Count == 0) return 1;
            int i = Txt.OrdenRareza.IndexOf(minima);
            return Rarezas.Where(r => Txt.OrdenRareza.IndexOf(r.Key) >= i).Sum(r => r.Value);
        }
    }
    class Alijo
    {
        public string Id, Nombre, Desc, Rareza, Tipo; public int NivMin, NivMax;
        public List<Pieza> Piezas = new List<Pieza>();
    }
    class Sel
    {
        public bool On; public bool Pris = true; public HashSet<string> Bonus = new HashSet<string>();
        public string RarezaMin = "";
    }

    static class Txt
    {
        public static readonly Dictionary<string, string> Clase = new Dictionary<string, string> {
            {"Mage","Mage"},{"Warrior","Warrior"},{"Rogue","Rogue"},{"Priest","Priest"} };
        public static readonly Dictionary<string, string> Bonus = new Dictionary<string, string> {
            {"CritChanceRating","Critical"},{"FervorRating","Fervor"},
            {"ArmorPenetrationRating","Armor Pen."},{"SpellPenetrationRating","Magic Pen."} };
        // nombres completos del juego (data.cdb, hoja attribute)
        public static readonly Dictionary<string, string> BonusLargo = new Dictionary<string, string> {
            {"CritChanceRating","Critical"},{"FervorRating","Fervor"},
            {"ArmorPenetrationRating","Armor Penetration"},{"SpellPenetrationRating","Magic Penetration"} };
        public static readonly Dictionary<string, string> Tipo = new Dictionary<string, string> {
            {"Head","Head"},{"Shoulders","Shoulders"},{"Chest","Chest"},{"Back","Back"},{"Hands","Hands"},
            {"Waist","Waist"},{"Legs","Legs"},{"Feet","Feet"},{"GearTrinket","Trinket"} };
        public static readonly Dictionary<string, string> Faccion = new Dictionary<string, string> {
            {"Manfish","#2EC4B6"},{"Kobold","#FF9F43"},{"Bee","#FFD23F"},{"Crimson","#FF5C6C"},
            {"Demon","#B072FF"},{"Swarowl","#5DA9FF"},{"Bagon","#8BD450"} };
        public static readonly List<string> OrdenRareza = new List<string> { "Common", "Uncommon", "Rare", "Epic", "Legendary" };
        public static readonly Dictionary<string, string> Rareza = new Dictionary<string, string> {
            {"Common","Common"},{"Uncommon","Uncommon"},{"Rare","Rare"},{"Epic","Epic"},{"Legendary","Legendary"} };
        public static readonly Dictionary<string, string> ColorRareza = new Dictionary<string, string> {
            {"Common","#E1E1E1"},{"Uncommon","#57BD38"},{"Rare","#3698FD"},{"Epic","#AA45FF"},{"Legendary","#FFC444"} };  // colores del juego (data.cdb, hoja rarity)
        public static readonly Dictionary<string, string> Arma = new Dictionary<string, string> {
            {"Staff","Staff"},{"Halos","Halos"},{"Daggers","Daggers"},{"Sword","Sword"},{"Shield","Shield"},
            {"Bow","Bow"},{"GreatAxe","Great Axe"} };
        // nombres de facciones y afinidades del juego (catalogo.json -> nombres)
        public static readonly Dictionary<string, string> FaccionNombre = new Dictionary<string, string>();
        public static readonly Dictionary<string, string> Afinidad = new Dictionary<string, string>();
        public static void Cargar(Dictionary<string, string> d, object o)
        {
            var m = o as Dictionary<string, object>; if (m == null) return;
            foreach (var kv in m) if (kv.Value != null) d[kv.Key] = Convert.ToString(kv.Value);
        }
        public static string De(Dictionary<string, string> d, string k)
        {
            string v; return k != null && d.TryGetValue(k, out v) ? v : (k ?? "");
        }
    }

    // ------------------------------------------------------------ Ventana
    public class Ventana : Window
    {
        // carpeta del juego: bot/juego.json (campo manual) -> deteccion en Steam -> ruta por defecto
        const string JUEGO_DEFECTO = @"C:\Program Files (x86)\Steam\steamapps\common\Farever";
        static string JUEGO = JUEGO_DEFECTO;
        static string MOD_CFG { get { return Path.Combine(JUEGO, @"hlx\config\mod-utils"); } }
        static string MOD_HL { get { return Path.Combine(JUEGO, @"hlx\mods\mod-utils\mod-utils.hl"); } }
        const double PRISMATIC = 0.10;   // probabilidad de prismatic (rollLuck)
        const double SEG_INTENTO = 44;   // duracion tipica si aun no hay datos

        string raiz, dirBot;
        List<Alijo> alijos = new List<Alijo>();
        List<string> clases = new List<string>();
        string alijoSel, claseSel;
        Dictionary<string, Sel> sel = new Dictionary<string, Sel>();
        bool cargando;
        DispatcherTimer guardarTimer, timer;

        // colores
        static Brush Br(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }
        static readonly Brush FONDO = Br("#0E1015"), PANEL = Br("#13161D"), CARTA = Br("#1A1E27"), BORDE = Br("#2A303C"),
            TEXTO = Br("#E8EAF0"), APAGADO = Br("#8A93A6"), TENUE = Br("#5C6578"), ACENTO = Br("#7C5CFF"),
            VERDE = Br("#2BD576"), AMBAR = Br("#FFB020"), ROJO = Br("#FF5C6C"), CIAN = Br("#2BB4EB"),
            // colores del tooltip del juego
            STAT_VAL = Br("#F5DD4A"), STAT_NOM = Br("#F4F4F4"), CLASE_OK = Br("#5BD15B"), TIPO_ROSA = Br("#E58BC8");
        static Brush Arcoiris()
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF6B9D"), 0));
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FFD23F"), 0.33));
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#3DDC97"), 0.66));
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#5DA9FF"), 1));
            g.Freeze(); return g;
        }
        static readonly Brush PRISMA = Arcoiris();

        // controles
        StackPanel gridAlijos; UniformGrid gridClases;
        StackPanel listaPiezas; TextBlock etiqPiezas, ayuda;
        TextBlock probGrande, probSub, probTitulo; Grid probBarra; StackPanel probHitos, probLeyenda;
        // progreso respecto a las runs esperadas (se reinicia al cambiar la seleccion)
        TextBlock progTitulo, progDer, progNota; Border progRelleno; Grid progPista; FrameworkElement progFila;
        string progFirma, progDesde;
        Dictionary<string, TextBlock> probPieza = new Dictionary<string, TextBlock>();
        TextBox inMax, inMin, inReint;
        CheckBox swRotar, swWifi;
        Border pill; TextBlock pillTxt, txtFase, txtFaseSub;
        Button btnIniciar, btnParar, btnPararYa, btnInstalar, btnProbar;
        TextBlock txtJuego, txtMod, txtConexion; System.Windows.Shapes.Ellipse dotJuego, dotMod;
        Border banner; TextBlock bannerTit, bannerTxt; Button bannerBtn;
        Dictionary<string, TextBlock> tiles = new Dictionary<string, TextBlock>();
        Dictionary<string, TextBlock> tilesSub = new Dictionary<string, TextBlock>();
        TextBlock ultimoCab; UniformGrid ultimoItems;
        Grid pestHist, pestStats, pestLog; StackPanel listaHist, listaStats; TextBox txtLog;
        List<ToggleButton> tabs = new List<ToggleButton>();

        public Ventana()
        {
            raiz = BuscarRaiz();
            dirBot = Path.Combine(raiz, "bot");
            Title = "Mafiia Farever Helper";
            JUEGO = ResolverJuego();
            var aj = Array.IndexOf(Environment.GetCommandLineArgs(), "--juego");   // solo para capturas de prueba
            if (aj > 0) JUEGO = Environment.GetCommandLineArgs()[aj + 1];
            // tamaño inicial dentro del area de trabajo (1080p con escalado 100-175 %, 1440p, 4K...)
            var wa = AreaMonitor();
            // ~10 % de margen por cada lado: ocupa como mucho el 80 % del area de trabajo
            Width = Math.Min(1360, Math.Round(wa.Width * 0.8)); Height = Math.Min(860, Math.Round(wa.Height * 0.8));
            MinWidth = Math.Min(900, wa.Width); MinHeight = Math.Min(540, wa.Height);
            Background = FONDO; Foreground = TEXTO;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FontSize = 13;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Estilos.XAML));
            SourceInitialized += (s, e) => TituloOscuro();
            // tras mostrarse (y tras el reajuste de WPF al monitor con otro escalado)
            Loaded += (s, e) => Dispatcher.BeginInvoke(new Action(() => { if (!RestaurarVentana()) EncajarEnMonitor(); }), DispatcherPriority.Loaded);

            CargarCatalogo();
            CargarSeleccion();
            var av = Environment.GetCommandLineArgs();
            int ia = Array.IndexOf(av, "--alijo");   // solo para capturas de prueba
            if (ia > 0 && ia + 1 < av.Length && alijos.Any(a => a.Id == av[ia + 1])) alijoSel = av[ia + 1];
            marco = new Border { Child = Construir() };
            marco.SizeChanged += (s, e) => AjustarEscala();
            Content = marco;
            cargando = true;
            RefrescarAlijos(); RefrescarClases(); RefrescarPiezas();
            cargando = false;

            guardarTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            guardarTimer.Tick += (s, e) => { guardarTimer.Stop(); Guardar(); };
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (s, e) => Refrescar();
            timer.Start();
            Refrescar();
            var argv = Environment.GetCommandLineArgs();
            int ic = Array.IndexOf(argv, "--captura");
            if (ic > 0 && ic + 1 < argv.Length)
            {
                var destino = argv[ic + 1];
                ShowActivated = false; Left = -4000; WindowStartupLocation = WindowStartupLocation.Manual;
                int it = Array.IndexOf(argv, "--tam");   // prueba: tamaño de ventana (DIP), p.ej. 1097x590
                if (it > 0 && it + 1 < argv.Length)
                {
                    var wh = argv[it + 1].Split('x');
                    MinWidth = 0; MinHeight = 0; Width = double.Parse(wh[0], CultureInfo.InvariantCulture); Height = double.Parse(wh[1], CultureInfo.InvariantCulture);
                }
                var cap = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                if (Array.IndexOf(argv, "--ajustes") > 0) Loaded += (s, e) => MostrarAjustes(true);
                int ib = Array.IndexOf(argv, "--buscar");
                if (ib > 0 && ib + 1 < argv.Length) { var qb = argv[ib + 1]; Loaded += (s, e) => txtBuscar.Text = qb; }
                if (Array.IndexOf(argv, "--stats") > 0)
                    Loaded += (s, e) => { foreach (var o in tabs) o.IsChecked = o == tabs[1]; pestHist.Visibility = Visibility.Collapsed; pestStats.Visibility = Visibility.Visible; pestLog.Visibility = Visibility.Collapsed; };
                cap.Tick += (s, e) =>
                {
                    cap.Stop();
                    if (Array.IndexOf(argv, "--guardar") > 0) Guardar();
                    var el = (FrameworkElement)Content;
                    if (Array.IndexOf(argv, "--previews") > 0)
                    {
                        // prueba: dibuja las previews (pieza base, ultimo roll y un arma) en lugar de la ventana
                        var fila = new WrapPanel { Background = FONDO, Width = 1400 };
                        var veil = BuscarPieza("Head_EManfish_Wiz"); if (veil != null) fila.Children.Add(PreviewContenido(veil, null));
                        var u = intentos.Count > 0 ? intentos[intentos.Count - 1] : null;
                        if (u != null) foreach (var x in J.A(u, "items")) { var pz = BuscarPieza(J.S(x, "id")); if (pz != null) fila.Children.Add(PreviewContenido(pz, x)); }
                        var arma = BuscarPieza("Daggers_Demondash"); if (arma != null) fila.Children.Add(PreviewContenido(arma, null));
                        var tr = BuscarPieza("Trinket_Demon_Crit") ?? alijos.SelectMany(a => a.Piezas).FirstOrDefault(x => x.Tipo == "GearTrinket"); if (tr != null) fila.Children.Add(PreviewContenido(tr, null));
                        fila.Measure(new Size(1400, double.PositiveInfinity)); fila.Arrange(new Rect(fila.DesiredSize)); fila.UpdateLayout();
                        el = fila;
                    }
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    var fondo = new DrawingVisual();
                    using (var dc = fondo.RenderOpen()) dc.DrawRectangle(FONDO, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
                    bmp.Render(fondo); bmp.Render(el);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using (var f = File.Create(destino)) enc.Save(f);
                    Close();
                };
                cap.Start();
            }
            Closing +=(s, e) => { GuardarVentana(); if (guardarTimer.IsEnabled) Guardar(); if (bandeja != null) bandeja.Dispose(); };
        }

        static string BuscarRaiz()
        {
            var d = AppDomain.CurrentDomain.BaseDirectory;
            for (int i = 0; i < 4 && d != null; i++)
            {
                if (File.Exists(Path.Combine(d, @"bot\bucle.py"))) return d;
                d = Path.GetDirectoryName(d.TrimEnd('\\'));
            }
            throw new Exception("No encuentro bot\\bucle.py junto a la aplicación.");
        }

        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int tipo, out uint x, out uint y);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(System.Drawing.Point p, uint flags);

        /** Area de trabajo (en DIP) del monitor donde se abre la ventana (el del raton, como CenterScreen). */
        static Rect AreaMonitor()
        {
            try
            {
                var raton = System.Windows.Forms.Control.MousePosition;
                var wa = System.Windows.Forms.Screen.FromPoint(raton).WorkingArea;
                uint dx, dy; double f = 1;
                if (GetDpiForMonitor(MonitorFromPoint(raton, 2), 0, out dx, out dy) == 0 && dx > 0) f = dx / 96.0;
                return new Rect(wa.X / f, wa.Y / f, wa.Width / f, wa.Height / f);
            }
            catch { return SystemParameters.WorkArea; }
        }

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr despues, int x, int y, int w, int alto, uint flags);

        /** Al abrir: rectangulo centrado con ~10 % de margen en el monitor donde aparece la ventana
            (en pixeles reales de ese monitor, sea cual sea su escalado). */
        // ---- posicion, tamaño, monitor y maximizado de la ventana entre sesiones (bot/ventana.json)
        [StructLayout(LayoutKind.Sequential)]
        struct COLOCACION { public int length, flags, showCmd; public int minX, minY, maxX, maxY; public RECTW normal; }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref COLOCACION p);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref COLOCACION p);
        string VENTANA_JSON { get { return Path.Combine(dirBot, "ventana.json"); } }

        void GuardarVentana()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--captura") > 0) return;
            try
            {
                var h = new WindowInteropHelper(this).Handle;
                var p = new COLOCACION { length = Marshal.SizeOf(typeof(COLOCACION)) };
                if (!GetWindowPlacement(h, ref p)) return;
                J.Escribir(VENTANA_JSON, new Dictionary<string, object> {
                    { "l", p.normal.L }, { "t", p.normal.T }, { "r", p.normal.R }, { "b", p.normal.B },
                    { "max", p.showCmd == 3 || (p.showCmd == 2 && (p.flags & 2) != 0) } });
            }
            catch { }
        }

        /** Vuelve a dejar la ventana como se cerro (pixeles reales del monitor). false si no hay dato valido. */
        bool RestaurarVentana()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--captura") > 0) return false;
            try
            {
                var o = J.Leer(VENTANA_JSON);
                if (o == null) return false;
                var r = new RECTW { L = (int)J.D(o, "l", 0), T = (int)J.D(o, "t", 0), R = (int)J.D(o, "r", 0), B = (int)J.D(o, "b", 0) };
                if (r.R - r.L < 200 || r.B - r.T < 150) return false;
                // el monitor sigue conectado: al menos un buen trozo de la barra de titulo queda dentro de alguna pantalla
                var titulo = new System.Drawing.Rectangle(r.L + 40, r.T, Math.Max(1, r.R - r.L - 80), 30);
                if (!System.Windows.Forms.Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(titulo))) return false;
                var h = new WindowInteropHelper(this).Handle;
                var p = new COLOCACION { length = Marshal.SizeOf(typeof(COLOCACION)), showCmd = 1, normal = r };
                // 1º se lleva al monitor: si cambia el escalado, WPF reajusta el tamaño a su manera (y a
                // veces tarde). Despues se fija el tamaño exacto y se comprueba un rato hasta que se queda.
                SetWindowPlacement(h, ref p);
                bool max = J.B(o, "max");
                int intentos = 0;
                var comprobar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                comprobar.Tick += (s, e) =>
                {
                    RECTW act; GetWindowRect(h, out act);
                    // (se compara el tamaño: la posicion de SetWindowPlacement va en coordenadas del area de trabajo)
                    bool igual = act.R - act.L == r.R - r.L && act.B - act.T == r.B - r.T;
                    if (!igual && ++intentos <= 12)
                    {
                        // tamaño en DIP para el escalado de este monitor, para que WPF no lo vuelva a cambiar
                        double f = VisualTreeHelper.GetDpi(this).DpiScaleX;
                        Width = (r.R - r.L) / f; Height = (r.B - r.T) / f;
                        SetWindowPlacement(h, ref p);
                        return;
                    }
                    comprobar.Stop();
                    if (max) { var pm = p; pm.showCmd = 3; SetWindowPlacement(h, ref pm); }
                };
                comprobar.Start();
                return true;
            }
            catch { return false; }
        }

        void EncajarEnMonitor()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--captura") > 0) return;
            try
            {
                var h = new WindowInteropHelper(this).Handle;
                var wa = System.Windows.Forms.Screen.FromHandle(h).WorkingArea;   // pixeles reales
                double f = VisualTreeHelper.GetDpi(this).DpiScaleX;                // escalado de ESE monitor
                // tamaño en DIP (WPF lo mantiene), ~10 % de margen por lado
                Width = Math.Min(1360, Math.Round(wa.Width / f * 0.8));
                Height = Math.Min(860, Math.Round(wa.Height / f * 0.8));
                UpdateLayout();
                // centrado en pixeles reales, sin tocar el tamaño
                RECTW r; GetWindowRect(h, out r);
                int w = r.R - r.L, alto = r.B - r.T;
                SetWindowPos(h, IntPtr.Zero, wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - alto) / 2, 0, 0, 0x0001 | 0x0004 | 0x0010);
            }
            catch { }
        }
        struct RECTW { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECTW r);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO f);
        [StructLayout(LayoutKind.Sequential)] struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags, uCount, dwTimeout; }
        void TituloOscuro()
        {
            try
            {
                var h = new WindowInteropHelper(this).Handle; int v = 1;
                DwmSetWindowAttribute(h, 20, ref v, 4);
                int c = 0x00151410; DwmSetWindowAttribute(h, 35, ref c, 4); // color del titulo (Win11)
            }
            catch { }
        }
        void Parpadear()
        {
            try
            {
                var f = new FLASHWINFO { hwnd = new WindowInteropHelper(this).Handle, dwFlags = 3 | 12, uCount = 0, dwTimeout = 0 };
                f.cbSize = (uint)Marshal.SizeOf(f); FlashWindowEx(ref f);
            }
            catch { }
        }

        // ------------------------------------------------ datos
        void CargarCatalogo()
        {
            var c = J.Leer(Path.Combine(dirBot, "catalogo.json"));
            if (c == null) throw new Exception("No encuentro bot\\catalogo.json (python bot\\generar_catalogo.py)");
            foreach (var k in J.A(c, "clases")) clases.Add(Convert.ToString(k));
            // textos tal y como aparecen en los archivos del juego
            var nom = J.G(c, "nombres");
            Txt.Cargar(Txt.Bonus, J.G(nom, "bonus")); Txt.Cargar(Txt.BonusLargo, J.G(nom, "bonus"));
            // abreviaturas cortas para que las tarjetas no ocupen dos lineas (el nombre completo va en el tooltip)
            Txt.Bonus["ArmorPenetrationRating"] = "Armor Pen"; Txt.Bonus["SpellPenetrationRating"] = "Magic Pen";
            Txt.Cargar(Txt.Rareza, J.G(nom, "rarezas"));
            Txt.Cargar(Txt.Tipo, J.G(nom, "tipos")); Txt.Cargar(Txt.Arma, J.G(nom, "tipos"));
            Txt.Cargar(Txt.FaccionNombre, J.G(nom, "facciones")); Txt.Cargar(Txt.Afinidad, J.G(nom, "afinidades"));
            foreach (var a in J.A(c, "alijos"))
            {
                var al = new Alijo { Id = J.S(a, "id"), Nombre = J.S(a, "nombre"), Desc = J.S(a, "descripcion"), Rareza = J.S(a, "rareza"), Tipo = J.S(a, "tipo") };
                var niv = J.A(a, "nivel");
                if (niv.Length == 2) { al.NivMin = Convert.ToInt32(niv[0]); al.NivMax = Convert.ToInt32(niv[1]); }
                foreach (var p in J.A(a, "piezas"))
                {
                    var pz = new Pieza { Id = J.S(p, "id"), Nombre = J.S(p, "nombre"), Tipo = J.S(p, "tipo"), Faccion = J.S(p, "faccion"),
                        Categoria = J.S(p, "categoria"), Afinidad = J.S(p, "afinidad"), Prismatic = J.B(p, "prismatic"), Rareza = J.S(p, "rareza") };
                    foreach (var x in J.A(p, "clases")) pz.Clases.Add(Convert.ToString(x));
                    foreach (var x in J.A(p, "bonus")) pz.Bonus.Add(Convert.ToString(x));
                    foreach (var x in J.A(p, "rarezas")) pz.Rarezas.Add(new KeyValuePair<string, double>(J.S(x, "id"), J.D(x, "prob", 0)));
                    LeerStats(J.A(p, "stats"), pz.Stats); LeerStats(J.A(p, "statsFlawless"), pz.StatsFlawless);
                    LeerBonus(J.G(p, "bonusVal"), pz.BonusVal); LeerBonus(J.G(p, "bonusValFlawless"), pz.BonusValFlawless);
                    al.Piezas.Add(pz);
                }
                alijos.Add(al);
            }
        }

        static void LeerStats(object[] a, List<KeyValuePair<string, int>> dst)
        {
            foreach (var x in a)
            {
                var par = x as object[]; if (par == null) { var l = x as System.Collections.ArrayList; if (l != null) par = l.ToArray(); }
                if (par != null && par.Length == 2) dst.Add(new KeyValuePair<string, int>(Convert.ToString(par[0]), Convert.ToInt32(par[1])));
            }
        }
        static void LeerBonus(object o, Dictionary<string, int> dst)
        {
            var d = o as Dictionary<string, object>; if (d == null) return;
            foreach (var kv in d) dst[kv.Key] = Convert.ToInt32(kv.Value);
        }

        string RutaObjetivos { get { return Path.Combine(dirBot, "objetivos.json"); } }

        void CargarSeleccion()
        {
            var o = J.Leer(RutaObjetivos);
            // primera vez (sin objetivos.json): nada seleccionado, el usuario elige desde cero
            if (o != null)
            {
                alijoSel = J.S(o, "alijo"); claseSel = J.S(o, "clase");
                foreach (var p in J.A(o, "piezas"))
                {
                    var s = new Sel { On = true, Pris = J.B(p, "prismatic"), RarezaMin = J.S(p, "rarezaMin") };
                    foreach (var b in J.A(p, "bonus")) s.Bonus.Add(Convert.ToString(b));
                    sel[J.S(p, "id")] = s;
                }
                foreach (var p in J.A(J.G(o, "ui"), "recuerdo"))
                {
                    var id = J.S(p, "id"); if (sel.ContainsKey(id)) continue;
                    var s = new Sel { On = false, Pris = J.G(p, "prismatic") == null || J.B(p, "prismatic"), RarezaMin = J.S(p, "rarezaMin") };
                    foreach (var b in J.A(p, "bonus")) s.Bonus.Add(Convert.ToString(b));
                    sel[id] = s;
                }
            }
            if (alijos.All(a => a.Id != alijoSel)) alijoSel = alijos[0].Id;
            if (!clases.Contains(claseSel)) claseSel = "Mage";
            opciones = J.G(o, "opciones");
        }
        object opciones;

        Alijo AlijoActual { get { return alijos.First(a => a.Id == alijoSel); } }
        IEnumerable<Pieza> PiezasClase { get { return AlijoActual.Piezas.Where(p => p.Clases.Contains(claseSel)); } }
        Sel SelDe(string id)
        {
            Sel s; if (!sel.TryGetValue(id, out s)) { s = new Sel(); sel[id] = s; }
            return s;
        }
        List<Pieza> Elegidas { get { return PiezasClase.Where(p => SelDe(p.Id).On).ToList(); } }

        void PedirGuardar() { if (cargando) return; guardarTimer.Stop(); guardarTimer.Start(); ActualizarResumen(); }

        void Guardar()
        {
            try
            {
                var piezas = new List<object>(); var recuerdo = new List<object>();
                foreach (var p in PiezasClase)
                {
                    var s = SelDe(p.Id);
                    var d = new Dictionary<string, object> {
                        {"id", p.Id}, {"nombre", p.Nombre},
                        {"bonus", s.Bonus.Where(b => p.Bonus.Contains(b)).ToArray()}, {"prismatic", s.Pris && p.Prismatic} };
                    if (p.EsArma && s.RarezaMin != "" && p.Rarezas.Any(r => r.Key == s.RarezaMin)) d["rarezaMin"] = s.RarezaMin;
                    (s.On ? piezas : recuerdo).Add(d);
                }
                var o = new Dictionary<string, object> {
                    {"alijo", alijoSel}, {"clase", claseSel}, {"piezas", piezas},
                    {"opciones", new Dictionary<string, object> {
                        {"max", Num(inMax, 0)}, {"maxMin", Num(inMin, 0)}, {"reintentos", Num(inReint, 2)},
                        {"rotar", swRotar.IsChecked == true}, {"wifi", swWifi.IsChecked == true} }},
                    {"ui", new Dictionary<string, object> { {"recuerdo", recuerdo} }} };
                J.Escribir(RutaObjetivos, o);
                // el mod lee alijo/clase de config.json al arrancar el juego: se mantiene en sintonia
                var rc = Path.Combine(MOD_CFG, "config.json");
                var c = J.Leer(rc) as Dictionary<string, object>;
                if (c != null && (J.S(c, "alijo") != alijoSel || J.S(c, "clase") != claseSel))
                {
                    c["alijo"] = alijoSel; c["clase"] = claseSel;
                    try { J.Escribir(rc, c); } catch { }
                }
            }
            catch (Exception e) { MostrarBanner("rojo", "No se pudo guardar", e.Message, null, null); }
        }

        static int Num(TextBox t, int def)
        {
            int v; return t != null && int.TryParse(t.Text.Trim(), out v) && v >= 0 ? v : def;
        }

        // ------------------------------------------------ construccion de la UI
        static TextBlock T(string s, double tam, Brush fg, FontWeight peso)
        {
            return new TextBlock { Text = s, FontSize = tam, Foreground = fg, FontWeight = peso, TextTrimming = TextTrimming.CharacterEllipsis };
        }
        static TextBlock Etiqueta(string s)
        {
            var t = T(s.ToUpperInvariant(), 11, TENUE, FontWeights.SemiBold); t.Margin = new Thickness(2, 22, 0, 10);
            return t;
        }
        static Border Tarjeta(UIElement hijo, Thickness pad)
        {
            return new Border { Background = CARTA, BorderBrush = BORDE, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = pad, Child = hijo };
        }
        static Border Insignia(string s, Brush fondo, Brush fg)
        {
            return new Border { Background = fondo, CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(0, 0, 6, 0),
                Child = T(s, 11.5, fg, FontWeights.SemiBold), VerticalAlignment = VerticalAlignment.Center };
        }
        static Brush Tinte(Brush b, byte alfa)
        {
            var c = ((SolidColorBrush)b).Color; var r = new SolidColorBrush(Color.FromArgb(alfa, c.R, c.G, c.B)); r.Freeze(); return r;
        }
        Style Est(string k) { return (Style)Resources[k]; }

        // iconos sacados del juego (tools/extraer_iconos.py -> app/iconos/<id>.png)
        Dictionary<string, ImageSource> iconos = new Dictionary<string, ImageSource>();
        ImageSource Imagen(string id)
        {
            ImageSource im;
            if (iconos.TryGetValue(id ?? "", out im)) return im;
            try
            {
                var ruta = Path.Combine(raiz, @"app\iconos\" + id + ".png");
                if (File.Exists(ruta))
                {
                    var b = new System.Windows.Media.Imaging.BitmapImage();
                    b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    b.UriSource = new Uri(ruta); b.EndInit(); b.Freeze(); im = b;
                }
            }
            catch { im = null; }
            iconos[id ?? ""] = im;
            return im;
        }
        static string ColorFaccion(string f)
        {
            var c = Txt.De(Txt.Faccion, f); return c.StartsWith("#") ? c : "#8A93A6";
        }
        // icono en una baldosa redondeada teñida con el color de la faccion (o de la rareza)
        FrameworkElement Icono(string id, double lado, string colorHex)
        {
            var col = Br(colorHex ?? "#8A93A6");
            var fondo = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            var cc = ((SolidColorBrush)col).Color;
            fondo.GradientStops.Add(new GradientStop(Color.FromArgb(70, cc.R, cc.G, cc.B), 0));
            fondo.GradientStops.Add(new GradientStop(Color.FromArgb(18, cc.R, cc.G, cc.B), 1));
            fondo.Freeze();
            var b = new Border { Width = lado, Height = lado, CornerRadius = new CornerRadius(lado * 0.22), Background = fondo,
                BorderBrush = Tinte(col, 110), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
            var im = Imagen(id);
            if (im != null)
            {
                var img = new Image { Source = im, Margin = new Thickness(lado * 0.08), Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                b.Child = img;
            }
            return b;
        }

        UIElement Construir()
        {
            var raizGrid = new Grid();
            raizGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(440) });
            raizGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ---------- panel izquierdo
            var izq = new Border { Background = PANEL, BorderBrush = BORDE, BorderThickness = new Thickness(0, 0, 1, 0) };
            var izqGrid = new Grid();
            izqGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            izqGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            izq.Child = izqGrid;

            var cab = new StackPanel { Margin = new Thickness(28, 26, 28, 6) };
            var logoFila = new StackPanel { Orientation = Orientation.Horizontal };
            var logo = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 12, 0) };
            try { logo.Background = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.Combine(raiz, @"app\icono.png")))); }
            catch { logo.Background = ACENTO; }
            logoFila.Children.Add(logo);
            var titulos = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titulos.Children.Add(T("Mafiia Farever Helper", 20, TEXTO, FontWeights.Bold));
            titulos.Children.Add(T("Relájate y disfruta", 12, APAGADO, FontWeights.Normal));
            logoFila.Children.Add(titulos);
            // boton de ajustes (tuerca) a la derecha del titulo
            var cabFila = new DockPanel();
            var btnAjustes = new Button { Style = Est("Boton"), Width = 38, Height = 38, Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center, ToolTip = "Ajustes",
                Content = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 17,
                    Foreground = TEXTO, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            btnAjustes.Click += (s, e) => MostrarAjustes(true);
            DockPanel.SetDock(btnAjustes, Dock.Right); cabFila.Children.Add(btnAjustes);
            cabFila.Children.Add(logoFila);
            cab.Children.Add(cabFila);
            izqGrid.Children.Add(cab);

            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetRow(scroll, 1);
            var cont = new StackPanel { Margin = new Thickness(28, 0, 22, 28) };
            scroll.Content = cont;
            izqGrid.Children.Add(scroll);

            cont.Children.Add(Etiqueta("Cache"));
            gridAlijos = new StackPanel();
            cont.Children.Add(gridAlijos);

            cont.Children.Add(Etiqueta("Clase"));
            gridClases = new UniformGrid { Columns = 4 };
            cont.Children.Add(gridClases);

            var cabPiezas = new DockPanel { Margin = new Thickness(0, 22, 0, 4) };
            var bNinguna = new Button { Content = "Quitar todas", Style = Est("Enlace"), VerticalAlignment = VerticalAlignment.Center };
            bNinguna.Click += (s, e) => { foreach (var p in PiezasClase) SelDe(p.Id).On = false; RefrescarPiezas(); PedirGuardar(); };
            DockPanel.SetDock(bNinguna, Dock.Right);
            cabPiezas.Children.Add(bNinguna);
            etiqPiezas = Etiqueta("Seleccionar Gear"); etiqPiezas.Margin = new Thickness(2, 0, 0, 0); etiqPiezas.VerticalAlignment = VerticalAlignment.Center;
            cabPiezas.Children.Add(etiqPiezas);
            cont.Children.Add(cabPiezas);
            ayuda = T("", 12, APAGADO, FontWeights.Normal);
            ayuda.TextWrapping = TextWrapping.Wrap; ayuda.TextTrimming = TextTrimming.None; ayuda.Margin = new Thickness(2, 0, 0, 10);
            cont.Children.Add(ayuda);
            cont.Children.Add(ConstruirBuscador());
            listaPiezas = new StackPanel();
            cont.Children.Add(listaPiezas);
            sinResultados = T("Ninguna pieza coincide. Prueba con otras letras: iniciales (vsg), tipo (casco, botas) o bonus (crit).", 12, APAGADO, FontWeights.Normal);
            sinResultados.TextWrapping = TextWrapping.Wrap; sinResultados.TextTrimming = TextTrimming.None; sinResultados.Margin = new Thickness(4, 6, 4, 10);
            sinResultados.Visibility = Visibility.Collapsed;
            cont.Children.Add(sinResultados);

            var opc = new Grid();
            opc.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            opc.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            inMax = Campo(opc, 0, "Máximo de intentos", "0 = sin límite", J.D(opciones, "max", 0));
            inMin = Campo(opc, 1, "Máximo de minutos", "0 = sin límite", J.D(opciones, "maxMin", 0));
            inReint = Campo(opc, 2, "Reintentos si algo falla", "solo antes de sacar el cache", J.D(opciones, "reintentos", 2));
            opc.RowDefinitions.Add(new RowDefinition());
            var lr = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            lr.Children.Add(T("Rotación de alts", 13, TEXTO, FontWeights.SemiBold));
            var lrs = T("Borra el alt más antiguo (111-444, nivel ≤ 5) antes de crear el siguiente", 11.5, APAGADO, FontWeights.Normal);
            lrs.TextWrapping = TextWrapping.Wrap; lr.Children.Add(lrs);
            Grid.SetRow(lr, 3); opc.Children.Add(lr);
            swRotar = new CheckBox { Style = Est("Interruptor"), IsChecked = J.G(opciones, "rotar") == null || J.B(opciones, "rotar"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            swRotar.Click += (s, e) => PedirGuardar();
            Grid.SetRow(swRotar, 3); Grid.SetColumn(swRotar, 1); opc.Children.Add(swRotar);
            // Wifi: saca, abre y devuelve el cache desde el spawn sin ir al banco (mod 0.21)
            opc.RowDefinitions.Add(new RowDefinition());
            var lw = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            lw.Children.Add(T("Wifi", 13, TEXTO, FontWeights.SemiBold));
            var lws = T("Usa el stash a distancia: sin montura, ruta ni banco (~16 s por intento). Apagado = la ruta de siempre", 11.5, APAGADO, FontWeights.Normal);
            lws.TextWrapping = TextWrapping.Wrap; lw.Children.Add(lws);
            Grid.SetRow(lw, 4); opc.Children.Add(lw);
            swWifi = new CheckBox { Style = Est("Interruptor"), IsChecked = J.B(opciones, "wifi"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            swWifi.Click += (s, e) => PedirGuardar();
            Grid.SetRow(swWifi, 4); Grid.SetColumn(swWifi, 1); opc.Children.Add(swWifi);

            raizGrid.Children.Add(izq);

            // ---------- ventana de ajustes (capa sobre toda la app)
            var envoltorio = new Grid();
            envoltorio.Children.Add(raizGrid);
            capaAjustes = new Grid { Background = new SolidColorBrush(Color.FromArgb(170, 4, 5, 8)), Visibility = Visibility.Collapsed };
            capaAjustes.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == capaAjustes) MostrarAjustes(false); };
            var panelAj = new StackPanel();
            var cabAj = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var cerrar = new Button { Style = Est("Boton"), Width = 32, Height = 32, Padding = new Thickness(0), ToolTip = "Cerrar (Esc)",
                Content = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12,
                    Foreground = APAGADO, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            cerrar.Click += (s, e) => MostrarAjustes(false);
            DockPanel.SetDock(cerrar, Dock.Right); cabAj.Children.Add(cerrar);
            var titAj = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titAj.Children.Add(new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 18,
                Foreground = Br("#B9A8FF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            titAj.Children.Add(T("Ajustes", 18, TEXTO, FontWeights.Bold));
            var ver = T("v" + VERSION_APP + "  ·  Mod Utils " + VersionMod(), 11.5, TENUE, FontWeights.Normal);
            ver.Margin = new Thickness(12, 4, 0, 0); ver.VerticalAlignment = VerticalAlignment.Center; titAj.Children.Add(ver);
            cabAj.Children.Add(titAj);
            panelAj.Children.Add(cabAj);
            // carpeta del juego
            panelAj.Children.Add(Etiqueta("Carpeta del juego"));
            var filaJ = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var botJ = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            btnDetectar = new Button { Content = "Detectar", Style = Est("Boton"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Olvida la carpeta elegida y vuelve a buscar el juego en Steam" };
            btnDetectar.Click += (s, e) => CambiarJuego(null);
            btnCarpeta = new Button { Content = "Cambiar…", Style = Est("Boton"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0) };
            btnCarpeta.Click += (s, e) => ElegirCarpetaJuego();
            botJ.Children.Add(btnDetectar); botJ.Children.Add(btnCarpeta);
            DockPanel.SetDock(botJ, Dock.Right); filaJ.Children.Add(botJ);
            var txtJ = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txtCarpeta = T("", 12, TEXTO, FontWeights.Normal); txtCarpeta.TextWrapping = TextWrapping.Wrap; txtCarpeta.TextTrimming = TextTrimming.None;
            txtCarpetaEstado = T("", 11.5, APAGADO, FontWeights.Normal); txtCarpetaEstado.Margin = new Thickness(0, 3, 0, 0);
            txtCarpetaEstado.TextWrapping = TextWrapping.Wrap; txtCarpetaEstado.TextTrimming = TextTrimming.None;
            txtJ.Children.Add(txtCarpeta); txtJ.Children.Add(txtCarpetaEstado);
            filaJ.Children.Add(txtJ);
            panelAj.Children.Add(filaJ);
            panelAj.Children.Add(Etiqueta("Bot"));
            panelAj.Children.Add(opc);
            panelAj.Children.Add(PanelSonido());
            // aplicar: reinicia el bot de forma segura (termina el intento en curso, con el cache
            // devuelto, y vuelve a arrancar solo con los ajustes nuevos)
            var pieAj = new Border { BorderBrush = BORDE, BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(0, 14, 0, 0) };
            var pieFila = new DockPanel();
            btnAplicar = new Button { Content = "Aplicar y reiniciar", Style = Est("BotonAcento"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            btnAplicar.Click += (s, e) => AplicarAjustes();
            DockPanel.SetDock(btnAplicar, Dock.Right); pieFila.Children.Add(btnAplicar);
            txtAplicar = T("", 11.5, APAGADO, FontWeights.Normal);
            txtAplicar.TextWrapping = TextWrapping.Wrap; txtAplicar.TextTrimming = TextTrimming.None; txtAplicar.VerticalAlignment = VerticalAlignment.Center;
            pieFila.Children.Add(txtAplicar);
            pieAj.Child = pieFila;
            panelAj.Children.Add(pieAj);
            var cajaAj = new Border { Background = PANEL, BorderBrush = BORDE, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16),
                Padding = new Thickness(24, 20, 24, 22), Width = 440, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.6, Color = Colors.Black },
                Child = panelAj };
            capaAjustes.Children.Add(cajaAj);
            envoltorio.Children.Add(capaAjustes);
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape && capaAjustes.Visibility == Visibility.Visible) { MostrarAjustes(false); e.Handled = true; } };

            // ---------- panel derecho
            var der = new Grid { Margin = new Thickness(28, 24, 28, 24) };
            Grid.SetColumn(der, 1);
            for (int i = 0; i < 4; i++) der.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            der.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            der.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            raizGrid.Children.Add(der);
            var cardProb = PanelProbabilidad();
            Grid.SetRow(cardProb, 5); der.Children.Add(cardProb);

            // barra superior
            var barra = new DockPanel();
            var botones = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            btnPararYa = new Button { Content = "Parar ya", Style = Est("BotonPeligro"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Detiene el bot inmediatamente (puede dejar el cache fuera del stash)" };
            btnParar = new Button { Content = "Parar tras este intento", Style = Est("Boton"), Margin = new Thickness(8, 0, 0, 0) };
            btnIniciar = new Button { Content = "▶  Iniciar", Style = Est("BotonAcento"), Margin = new Thickness(8, 0, 0, 0), MinWidth = 130 };
            btnIniciar.Click += (s, e) => Iniciar();
            // parar a mano cancela un reinicio pendiente
            btnParar.Click += (s, e) => { reiniciarPendiente = false; PararTrasIntento(); };
            btnPararYa.Click += (s, e) => { reiniciarPendiente = false; PararYa(); };
            botones.Children.Add(btnPararYa); botones.Children.Add(btnParar); botones.Children.Add(btnIniciar);
            DockPanel.SetDock(botones, Dock.Right);
            barra.Children.Add(botones);
            var estadoPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            pill = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5, 14, 6), VerticalAlignment = VerticalAlignment.Center };
            var pillFila = new StackPanel { Orientation = Orientation.Horizontal };
            var punto = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Brushes.White, Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var anim = new DoubleAnimation(1, 0.25, TimeSpan.FromSeconds(0.9)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
            punto.BeginAnimation(OpacityProperty, anim);
            pillFila.Children.Add(punto);
            pillTxt = T("Detenido", 12.5, Brushes.White, FontWeights.SemiBold);
            pillFila.Children.Add(pillTxt);
            pill.Child = pillFila;
            pill.ToolTip = "El bot corre en segundo plano: sigue aunque cierres esta ventana, y al reabrirla la app lo vuelve a mostrar.";
            estadoPanel.Children.Add(pill);
            var faseP = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            txtFase = T("—", 18, TEXTO, FontWeights.SemiBold);
            txtFaseSub = T("", 12, APAGADO, FontWeights.Normal);
            faseP.Children.Add(txtFase); faseP.Children.Add(txtFaseSub);
            estadoPanel.Children.Add(faseP);
            barra.Children.Add(estadoPanel);
            der.Children.Add(barra);

            // fila de sistema
            var sisFila = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var progCard = PanelProgreso();
            DockPanel.SetDock(progCard, Dock.Right); sisFila.Children.Add(progCard);
            var sis = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            sisFila.Children.Add(sis);
            dotJuego = Punto(); txtJuego = T("Juego: …", 12, APAGADO, FontWeights.Normal);
            sis.Children.Add(Chip(dotJuego, txtJuego));
            dotMod = Punto(); txtMod = T("Mod: …", 12, APAGADO, FontWeights.Normal);
            sis.Children.Add(Chip(dotMod, txtMod));
            btnInstalar = new Button { Content = "Instalar mod", Style = Est("Enlace"), Margin = new Thickness(0, 0, 14, 0), Visibility = Visibility.Collapsed };
            btnInstalar.Click += (s, e) => InstalarMod();
            sis.Children.Add(btnInstalar);
            btnProbar = new Button { Content = "Probar conexión", Style = Est("Enlace"), Margin = new Thickness(0, 0, 10, 0) };
            btnProbar.Click += (s, e) => ProbarConexion();
            sis.Children.Add(btnProbar);
            txtConexion = T("", 12, APAGADO, FontWeights.Normal); txtConexion.VerticalAlignment = VerticalAlignment.Center;
            sis.Children.Add(txtConexion);
            Grid.SetRow(sisFila, 1); der.Children.Add(sisFila);

            // banner
            banner = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 16, 0, 0), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(1) };
            var bd = new DockPanel();
            bannerBtn = new Button { Style = Est("Boton"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(bannerBtn, Dock.Right); bd.Children.Add(bannerBtn);
            var bt = new StackPanel();
            bannerTit = T("", 15, TEXTO, FontWeights.Bold);
            bannerTxt = T("", 12.5, TEXTO, FontWeights.Normal); bannerTxt.TextWrapping = TextWrapping.Wrap; bannerTxt.TextTrimming = TextTrimming.None; bannerTxt.Margin = new Thickness(0, 3, 0, 0);
            bt.Children.Add(bannerTit); bt.Children.Add(bannerTxt); bd.Children.Add(bt);
            banner.Child = bd;
            Grid.SetRow(banner, 2); der.Children.Add(banner);

            // baldosas + ultimo intento
            var medio = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            var baldosas = new UniformGrid { Columns = 4, Rows = 2 };
            Baldosa(baldosas, "tiempo", "Tiempo en marcha");
            Baldosa(baldosas, "intentos", "Intentos (sesión)");
            Baldosa(baldosas, "alt", "Alt actual");
            Baldosa(baldosas, "media", "Media por intento");
            Baldosa(baldosas, "hora", "Intentos por hora");
            Baldosa(baldosas, "cerca", "Casi (sesión)");
            Baldosa(baldosas, "prob", "Probabilidad / intento");
            Baldosa(baldosas, "total", "Histórico");
            medio.Children.Add(baldosas);

            var ult = new StackPanel();
            ultimoCab = T("Último intento", 13, APAGADO, FontWeights.SemiBold); ultimoCab.Margin = new Thickness(2, 8, 0, 8);
            ult.Children.Add(ultimoCab);
            ultimoItems = new UniformGrid { Columns = 2 };
            ult.Children.Add(ultimoItems);
            medio.Children.Add(ult);
            Grid.SetRow(medio, 3); der.Children.Add(medio);

            // pestañas
            var abajo = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            abajo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            abajo.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var cabTabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            abajo.Children.Add(cabTabs);
            var cuerpo = new Border { Background = CARTA, BorderBrush = BORDE, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), ClipToBounds = true };
            Grid.SetRow(cuerpo, 1); abajo.Children.Add(cuerpo);
            var cuerpoGrid = new Grid(); cuerpo.Child = cuerpoGrid;

            pestHist = new Grid(); listaHist = new StackPanel { Margin = new Thickness(6) };
            pestHist.Children.Add(new ScrollViewer { Content = listaHist, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            pestStats = new Grid(); listaStats = new StackPanel { Margin = new Thickness(16, 10, 16, 12) };
            pestStats.Children.Add(new ScrollViewer { Content = listaStats, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            pestLog = new Grid();
            txtLog = new TextBox { IsReadOnly = true, Background = Brushes.Transparent, Foreground = Br("#B8C0D0"), BorderThickness = new Thickness(0),
                FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Padding = new Thickness(14, 10, 14, 10),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, TextWrapping = TextWrapping.Wrap };
            pestLog.Children.Add(txtLog);
            foreach (var g in new[] { pestHist, pestStats, pestLog }) cuerpoGrid.Children.Add(g);
            Pestana(cabTabs, "Historial", pestHist);
            Pestana(cabTabs, "Estadísticas", pestStats);
            Pestana(cabTabs, "Registro del bot", pestLog);
            tabs[0].IsChecked = true; pestStats.Visibility = Visibility.Collapsed; pestLog.Visibility = Visibility.Collapsed;
            Grid.SetRow(abajo, 4); der.Children.Add(abajo);

            return envoltorio;
        }

        Grid capaAjustes;
        Button btnAplicar; TextBlock txtAplicar;
        bool reiniciarPendiente;
        string ARGS_LANZADOS { get { return Path.Combine(dirBot, "args_lanzados.txt"); } }

        /** Argumentos de bucle.py que salen de los ajustes (sin rutas). */
        string ArgsAjustes()
        {
            var a = "--max " + Num(inMax, 0) + " --reintentos " + Num(inReint, 2);
            if (Num(inMin, 0) > 0) a += " --max-min " + Num(inMin, 0);
            if (swRotar.IsChecked == true) a += " --auto-borrar";
            if (swWifi.IsChecked == true) a += " --wifi";
            return a;
        }

        void AplicarAjustes()
        {
            Guardar();
            if (!corriendo) { ActualizarAplicar(); return; }
            reiniciarPendiente = true;
            PararTrasIntento();
            ActualizarAplicar();
        }

        /** Se llama en cada refresco: lanza el reinicio pendiente y pinta el estado del boton. */
        void ActualizarAplicar()
        {
            if (btnAplicar == null) return;
            bool arrancando = !corriendo && (DateTime.Now - lanzado).TotalSeconds < 8;
            if (reiniciarPendiente && !corriendo && !arrancando)
            {
                reiniciarPendiente = false;
                int salida = (int)J.D(est, "salida", -1);
                // solo se relanza tras una parada limpia; con objetivo, error o cache fuera, no
                if (salida == 0 && !File.Exists(Path.Combine(dirBot, "ALIJO_FUERA"))) Iniciar();
            }
            string lanzados = null;
            try { lanzados = File.Exists(ARGS_LANZADOS) ? File.ReadAllText(ARGS_LANZADOS).Trim() : null; } catch { }
            bool distintos = lanzados != ArgsAjustes();
            if (reiniciarPendiente)
            {
                btnAplicar.IsEnabled = false; btnAplicar.Content = "Reiniciando…";
                txtAplicar.Text = "El bot termina el intento en curso (con el cache devuelto) y arranca solo con los ajustes nuevos.";
                txtAplicar.Foreground = AMBAR;
            }
            else if (!corriendo)
            {
                btnAplicar.IsEnabled = false; btnAplicar.Content = "Aplicar y reiniciar";
                txtAplicar.Text = "El bot está parado: los ajustes ya están guardados y se usarán al pulsar Iniciar.";
                txtAplicar.Foreground = APAGADO;
            }
            else if (distintos)
            {
                btnAplicar.IsEnabled = true; btnAplicar.Content = "Aplicar y reiniciar";
                txtAplicar.Text = "Hay cambios sin aplicar. El reinicio espera a que acabe el intento en curso.";
                txtAplicar.Foreground = TEXTO;
            }
            else
            {
                btnAplicar.IsEnabled = false; btnAplicar.Content = "Aplicar y reiniciar";
                txtAplicar.Text = "✓ El bot ya está usando estos ajustes.";
                txtAplicar.Foreground = VERDE;
            }
        }

        void MostrarAjustes(bool ver)
        {
            if (capaAjustes == null) return;
            ActualizarAplicar();
            if (!ver) { capaAjustes.Visibility = Visibility.Collapsed; return; }
            capaAjustes.Opacity = 0;
            capaAjustes.Visibility = Visibility.Visible;
            capaAjustes.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        }

        static System.Windows.Shapes.Ellipse Punto()
        {
            return new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = TENUE, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        }
        static Border Chip(UIElement a, UIElement b)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(a); p.Children.Add(b);
            return new Border { Background = CARTA, BorderBrush = BORDE, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 12, 6), Margin = new Thickness(0, 0, 10, 0), Child = p };
        }

        TextBox Campo(Grid g, int fila, string titulo, string sub, double valor)
        {
            g.RowDefinitions.Add(new RowDefinition());
            var l = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            l.Children.Add(T(titulo, 13, TEXTO, FontWeights.SemiBold));
            l.Children.Add(T(sub, 11.5, APAGADO, FontWeights.Normal));
            Grid.SetRow(l, fila); g.Children.Add(l);
            var t = new TextBox { Text = ((int)valor).ToString(), Style = Est("Entrada"), VerticalAlignment = VerticalAlignment.Center };
            t.TextChanged += (s, e) => PedirGuardar();
            t.PreviewTextInput += (s, e) => { e.Handled = !e.Text.All(char.IsDigit); };
            Grid.SetRow(t, fila); Grid.SetColumn(t, 1); g.Children.Add(t);
            return t;
        }

        void Baldosa(UniformGrid g, string clave, string titulo)
        {
            var p = new StackPanel();
            p.Children.Add(T(titulo, 11, APAGADO, FontWeights.SemiBold));
            var v = T("—", 20, TEXTO, FontWeights.SemiBold); v.Margin = new Thickness(0, 1, 0, 0);
            p.Children.Add(v);
            var sub = T("", 11, TENUE, FontWeights.Normal);
            p.Children.Add(sub);
            var b = Tarjeta(p, new Thickness(14, 8, 14, 8)); b.Margin = new Thickness(0, 0, 10, 10);
            g.Children.Add(b);
            tiles[clave] = v; tilesSub[clave] = sub;
        }

        void Pestana(Panel cab, string titulo, Grid contenido)
        {
            var t = new ToggleButton { Content = titulo, Style = Est("Pestana") };
            t.Click += (s, e) =>
            {
                foreach (var o in tabs) o.IsChecked = o == t;
                foreach (var g in new[] { pestHist, pestStats, pestLog }) g.Visibility = g == contenido ? Visibility.Visible : Visibility.Collapsed;
                if (contenido == pestLog) txtLog.ScrollToEnd();
            };
            tabs.Add(t); cab.Children.Add(t);
        }

        // ------------------------------------------------ panel izquierdo dinamico
        void RefrescarAlijos()
        {
            gridAlijos.Children.Clear();
            foreach (var grupo in new[] { "equipo", "armas" })
            {
                var deGrupo = alijos.Where(a => (a.Tipo == "armas") == (grupo == "armas")).ToList();
                if (deGrupo.Count == 0) continue;
                var niveles = deGrupo.Select(x => x.NivMin == x.NivMax ? "Nivel " + x.NivMax : "Nivel " + x.NivMin + "–" + x.NivMax).Distinct().ToList();
                var sub = T((grupo == "armas" ? "Weapon" : "Gear") + (niveles.Count == 1 ? "  ·  " + niveles[0] : ""), 11.5, APAGADO, FontWeights.SemiBold);
                sub.Margin = new Thickness(2, gridAlijos.Children.Count == 0 ? 0 : 6, 0, 6);
                gridAlijos.Children.Add(sub);
                var ug = new UniformGrid { Columns = 2 };
                gridAlijos.Children.Add(ug);
                foreach (var a in deGrupo)
                {
                    var al = a;
                    var fila = new DockPanel();
                    var ico = Icono(a.Id, 30, Txt.De(Txt.ColorRareza, a.Rareza)); ico.Margin = new Thickness(0, 0, 9, 0);
                    DockPanel.SetDock(ico, Dock.Left); fila.Children.Add(ico);
                    var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    fila.Children.Add(p);
                    var nom = T(a.Nombre.Replace(" Cache II", " Cache II"), 12.5, TEXTO, FontWeights.SemiBold); nom.TextWrapping = TextWrapping.Wrap; nom.TextTrimming = TextTrimming.None;
                    p.Children.Add(nom);
                    var niv = a.NivMin == a.NivMax ? "Nivel " + a.NivMin : "Nivel " + a.NivMin + "–" + a.NivMax;
                    var rz = Txt.De(Txt.Rareza, a.Rareza);
                    var origen = a.Desc.Contains("Nightling") ? " · " + Txt.De(Txt.FaccionNombre, "Demon") : "";
                    var sub2 = T(rz + origen, 11, APAGADO, FontWeights.Normal); sub2.Margin = new Thickness(0, 1, 0, 0);
                    p.Children.Add(sub2);
                    var b = new ToggleButton { Content = fila, Style = Est("Carta"), IsChecked = a.Id == alijoSel, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(9, 8, 8, 8),
                        ToolTip = a.Desc + "\n(" + a.Id + ")" };
                    b.Click += (s, e) => { alijoSel = al.Id; RefrescarAlijos(); RefrescarPiezas(); PedirGuardar(); };
                    ug.Children.Add(b);
                }
            }
        }

        void RefrescarClases()
        {
            gridClases.Children.Clear();
            foreach (var c in clases)
            {
                var cl = c;
                var b = new ToggleButton { Content = Txt.De(Txt.Clase, c), Style = Est("Segmento"), IsChecked = c == claseSel, Margin = new Thickness(0, 0, 6, 0) };
                b.Click += (s, e) => { claseSel = cl; RefrescarClases(); RefrescarPiezas(); PedirGuardar(); };
                gridClases.Children.Add(b);
            }
        }

        // ------------------------------------------------ buscador de piezas
        TextBox txtBuscar; TextBlock txtBuscarCuenta, txtBuscarPista, sinResultados;
        readonly List<KeyValuePair<Pieza, ToggleButton>> cartasPiezas = new List<KeyValuePair<Pieza, ToggleButton>>();

        FrameworkElement ConstruirBuscador()
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            txtBuscar = new TextBox { Style = Est("Entrada"), Padding = new Thickness(32, 8, 70, 8), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Left, TextAlignment = TextAlignment.Left,
                ToolTip = "Busca por iniciales (vsg), parte del nombre (veil, sea god), tipo (head, casco, botas), facción (kobold) o bonus (crit).\n" +
                          "Varias palabras afinan la búsqueda (casco crit).\nEnter: marca o desmarca el primer resultado · Esc: borrar · Ctrl+F: buscar" };
            g.Children.Add(txtBuscar);
            var lupa = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = APAGADO,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), IsHitTestVisible = false };
            g.Children.Add(lupa);
            txtBuscarPista = T("Buscar pieza…  (vsg, casco, crit)", 13, TENUE, FontWeights.Normal);
            txtBuscarPista.VerticalAlignment = VerticalAlignment.Center; txtBuscarPista.Margin = new Thickness(33, 0, 0, 0); txtBuscarPista.IsHitTestVisible = false;
            g.Children.Add(txtBuscarPista);
            txtBuscarCuenta = T("", 11.5, APAGADO, FontWeights.SemiBold);
            txtBuscarCuenta.HorizontalAlignment = HorizontalAlignment.Right; txtBuscarCuenta.VerticalAlignment = VerticalAlignment.Center;
            txtBuscarCuenta.Margin = new Thickness(0, 0, 12, 0); txtBuscarCuenta.IsHitTestVisible = false;
            g.Children.Add(txtBuscarCuenta);
            txtBuscar.TextChanged += (s, e) => { txtBuscarPista.Visibility = txtBuscar.Text == "" ? Visibility.Visible : Visibility.Collapsed; FiltrarPiezas(); };
            txtBuscar.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && txtBuscar.Text != "") { txtBuscar.Text = ""; e.Handled = true; }
                else if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    if (txtBuscar.Text.Trim() == "" || listaPiezas.Children.Count == 0) return;
                    var card = listaPiezas.Children[0] as ToggleButton;
                    var par = cartasPiezas.FirstOrDefault(kv => kv.Value == card);
                    if (card == null || par.Key == null) return;
                    card.IsChecked = card.IsChecked != true;
                    SelDe(par.Key.Id).On = card.IsChecked == true;
                    PedirGuardar();
                    txtBuscar.SelectAll();   // para escribir la siguiente busqueda directamente
                }
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { txtBuscar.Focus(); txtBuscar.SelectAll(); e.Handled = true; }
            };
            return g;
        }

        void FiltrarPiezas()
        {
            if (txtBuscar == null || listaPiezas == null) return;
            var q = NormalizarBusqueda(txtBuscar.Text);
            listaPiezas.Children.Clear();
            if (q == "")
            {
                // sin busqueda: primero las seleccionadas y despues el resto, cada grupo en su orden original
                foreach (var kv in cartasPiezas.Where(kv => SelDe(kv.Key.Id).On)) listaPiezas.Children.Add(kv.Value);
                foreach (var kv in cartasPiezas.Where(kv => !SelDe(kv.Key.Id).On)) listaPiezas.Children.Add(kv.Value);
                txtBuscarCuenta.Text = "";
                sinResultados.Visibility = Visibility.Collapsed;
                return;
            }
            var orden = cartasPiezas.Select((kv, i) => new { kv, i, s = PuntuarPieza(q, kv.Key) })
                .Where(x => x.s > 0).OrderByDescending(x => x.s).ThenBy(x => x.i).ToList();
            foreach (var x in orden) listaPiezas.Children.Add(x.kv.Value);
            txtBuscarCuenta.Text = orden.Count + " de " + cartasPiezas.Count;
            sinResultados.Visibility = orden.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        static string NormalizarBusqueda(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var ch in d)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat == UnicodeCategory.NonSpacingMark) continue;
                if (ch == '\'' || ch == '’') continue;            // hiveracer's -> hiveracers
                sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
            }
            return string.Join(" ", sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }

        // sinonimos (español y abreviaturas) del tipo de pieza / arma y de algunos bonus
        static readonly Dictionary<string, string> SinonimosBusqueda = new Dictionary<string, string>
        {
            {"head", "casco cabeza yelmo helm helmet"}, {"shoulders", "hombreras hombros hombrera"}, {"chest", "pecho torso peto armadura coraza"},
            {"back", "capa espalda cloak cape"}, {"hands", "guantes manos gloves"}, {"waist", "cinturon cintura faja belt"},
            {"legs", "piernas pantalones pantalon grebas pants"}, {"feet", "botas pies boots zapatos"}, {"trinket", "abalorio amuleto baratija"},
            {"ring", "anillo"}, {"neck", "collar"}, {"necklace", "collar"}, {"staff", "baston"}, {"daggers", "dagas daga"}, {"dagger", "daga"},
            {"sword", "espada"}, {"swords", "espadas"}, {"bow", "arco"}, {"wand", "varita"}, {"mace", "maza"}, {"axe", "hacha"}, {"hammer", "martillo"},
            {"shield", "escudo"}, {"spear", "lanza"}, {"critical", "crit critico"}, {"armor pen", "armorpen apen"}, {"magic pen", "magicpen mpen"},
        };

        class IndicePieza { public string[] Nombre, Otros; public string Iniciales, InicialesSin, Compacto; }
        readonly Dictionary<string, IndicePieza> indicesBusqueda = new Dictionary<string, IndicePieza>();
        static readonly HashSet<string> Vacias = new HashSet<string> { "of", "the", "a", "an", "de", "la", "el", "los", "las", "del" };

        IndicePieza IndiceDe(Pieza p)
        {
            IndicePieza ix;
            if (indicesBusqueda.TryGetValue(p.Id, out ix)) return ix;
            var nombre = NormalizarBusqueda(p.Nombre).Split(' ');
            var otros = new List<string>();
            Action<string> mas = t =>
            {
                var n = NormalizarBusqueda(t);
                if (n == "") return;
                otros.AddRange(n.Split(' '));
                string sin;
                if (SinonimosBusqueda.TryGetValue(n, out sin)) otros.AddRange(sin.Split(' '));
            };
            mas(p.EsArma ? Txt.De(Txt.Arma, p.Tipo) : Txt.De(Txt.Tipo, p.Tipo));
            mas(Txt.De(Txt.FaccionNombre, p.Faccion));
            if (!string.IsNullOrEmpty(p.Afinidad)) mas(Txt.De(Txt.Afinidad, p.Afinidad));
            foreach (var b in p.Bonus) { mas(Txt.De(Txt.Bonus, b)); mas(Txt.De(Txt.BonusLargo, b)); }
            foreach (var c in p.Clases) mas(Txt.De(Txt.Clase, c));
            ix = new IndicePieza
            {
                Nombre = nombre,
                Otros = otros.Distinct().ToArray(),
                Iniciales = new string(nombre.Where(w => w.Length > 0).Select(w => w[0]).ToArray()),
                InicialesSin = new string(nombre.Where(w => w.Length > 0 && !Vacias.Contains(w)).Select(w => w[0]).ToArray()),
                Compacto = string.Join("", nombre)
            };
            indicesBusqueda[p.Id] = ix;
            return ix;
        }

        /** 0 = no coincide. Cada palabra de la busqueda tiene que encajar en algo de la pieza. */
        double PuntuarPieza(string q, Pieza p)
        {
            var ix = IndiceDe(p);
            double total = 0;
            foreach (var tok in q.Split(' '))
            {
                double mejor = 0;
                foreach (var w in ix.Nombre)
                {
                    if (w == tok) mejor = Math.Max(mejor, 4);
                    else if (w.StartsWith(tok)) mejor = Math.Max(mejor, 3);
                    else if (tok.Length >= 3 && w.Contains(tok)) mejor = Math.Max(mejor, 2);
                }
                if (tok.Length >= 2 && ix.InicialesSin.StartsWith(tok)) mejor = Math.Max(mejor, 3.5);
                else if (tok.Length >= 2 && EsSubsecuencia(tok, ix.Iniciales)) mejor = Math.Max(mejor, 2.5);
                foreach (var w in ix.Otros)
                {
                    if (w == tok) mejor = Math.Max(mejor, 2.5);
                    else if (w.StartsWith(tok)) mejor = Math.Max(mejor, 2);
                }
                // letras sueltas en orden dentro del nombre (sea goddess -> "sgod"), empezando por el inicio de una palabra
                if (mejor == 0 && tok.Length >= 3 && ix.Nombre.Any(w => w.Length > 0 && w[0] == tok[0]) && EsSubsecuencia(tok, ix.Compacto)) mejor = 1;
                // una errata (godess -> goddess)
                if (mejor == 0 && tok.Length >= 4)
                    foreach (var w in ix.Nombre.Concat(ix.Otros))
                    {
                        var pre = w.Length > tok.Length + 1 ? w.Substring(0, tok.Length + 1) : w;
                        if (Distancia(w, tok) <= 1 || Distancia(pre, tok) <= 1) { mejor = 1.5; break; }
                    }
                if (mejor == 0) return 0;
                total += mejor;
            }
            return total;
        }

        static bool EsSubsecuencia(string a, string b)
        {
            int i = 0;
            foreach (var ch in b) if (i < a.Length && a[i] == ch) i++;
            return i == a.Length;
        }

        static int Distancia(string a, string b)
        {
            if (Math.Abs(a.Length - b.Length) > 1) return 9;
            var prev = new int[b.Length + 1]; var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }

        void RefrescarPiezas()
        {
            listaPiezas.Children.Clear(); probPieza.Clear(); cartasPiezas.Clear();
            bool armas = AlijoActual.Tipo == "armas";
            etiqPiezas.Text = (armas ? "Seleccionar Weapon" : "Seleccionar Gear").ToUpperInvariant();
            ayuda.Text = armas ? "Marca las armas que quieres y, si quieres, la rareza mínima. Abajo ves la probabilidad de cada run."
                : "Marca las piezas que quieres. Sin bonus marcado vale cualquiera; solo salen los bonus que esa pieza puede tener.";
            foreach (var p in PiezasClase)
            {
                var pz = p; var s = SelDe(p.Id);
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                // columna del icono: icono + boton Prismatic justo debajo, del mismo ancho
                const double LADO = 56;
                var colIco = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Width = LADO, Margin = new Thickness(0, 0, 0, 6) };
                var ico = Icono(p.Id, LADO, p.EsArma ? Txt.De(Txt.ColorRareza, "Epic") : ColorFaccion(p.Faccion));
                colIco.Children.Add(ico);
                ToggleButton pr = null;
                if (!p.EsArma && p.Prismatic)
                {
                    pr = new ToggleButton { Content = "Prismatic", Style = Est("ChipPrismaMini"), IsChecked = s.Pris, Margin = new Thickness(0, 5, 0, 0),
                        ToolTip = "Exigir que salga Prismatic (10 % de las veces)" };
                    pr.Click += (o, e) => { s.Pris = pr.IsChecked == true; if (!s.On) { s.On = true; RefrescarPiezas(); } PedirGuardar(); };
                    colIco.Children.Add(pr);
                }
                g.Children.Add(colIco);
                var c = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(c, 1); g.Children.Add(c);
                var fila = new DockPanel();
                var marca = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center };
                var check = T("✓", 12, Brushes.White, FontWeights.Bold); check.HorizontalAlignment = HorizontalAlignment.Center; check.VerticalAlignment = VerticalAlignment.Center; check.Margin = new Thickness(0, -1, 0, 0);
                marca.Child = check;
                DockPanel.SetDock(marca, Dock.Right); fila.Children.Add(marca);
                fila.Children.Add(T(p.Nombre, 13.5, TEXTO, FontWeights.SemiBold));
                c.Children.Add(fila);
                var subFila = new DockPanel();
                var pp = T("", 11.5, Br("#B9A8FF"), FontWeights.SemiBold); pp.Margin = new Thickness(8, 0, 0, 0);
                pp.ToolTip = "Probabilidad de que un run te dé esta pieza tal y como la has pedido";
                DockPanel.SetDock(pp, Dock.Right); subFila.Children.Add(pp); probPieza[p.Id] = pp;
                subFila.Children.Add(T(SubtituloPieza(p), 11.5, APAGADO, FontWeights.Normal));
                c.Children.Add(subFila);
                var chips = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
                if (p.EsArma && p.Rarezas.Count > 0)
                {
                    // rareza minima: una sola opcion (o ninguna = cualquiera)
                    var grupo = new List<ToggleButton>();
                    foreach (var r in p.Rarezas)
                    {
                        var rr = r.Key;
                        bool ultima = r.Key == p.Rarezas[p.Rarezas.Count - 1].Key;
                        var txt = Txt.De(Txt.Rareza, rr) + (ultima ? "" : "+") + "  " + (p.ProbRareza(rr) * 100).ToString(p.ProbRareza(rr) < 0.1 ? "0.0" : "0", Cultura) + " %";
                        var t = new ToggleButton { Content = txt, Style = Est("Chip"), IsChecked = s.RarezaMin == rr, Margin = new Thickness(0, 0, 6, 6),
                            ToolTip = ultima ? "Solo " + Txt.De(Txt.Rareza, rr) : Txt.De(Txt.Rareza, rr) + " o mejor" };
                        t.Click += (o, e) =>
                        {
                            s.RarezaMin = t.IsChecked == true ? rr : "";
                            foreach (var x in grupo) if (x != t) x.IsChecked = false;
                            if (!s.On) { s.On = true; RefrescarPiezas(); }
                            PedirGuardar();
                        };
                        grupo.Add(t); chips.Children.Add(t);
                    }
                }
                else
                {
                    foreach (var b in p.Bonus)
                    {
                        var bb = b;
                        var t = new ToggleButton { Content = Txt.De(Txt.Bonus, b), Style = Est("Chip"), IsChecked = s.Bonus.Contains(b), Margin = new Thickness(0, 0, 6, 6), ToolTip = Txt.De(Txt.BonusLargo, b) };
                        t.Click += (o, e) => { if (t.IsChecked == true) s.Bonus.Add(bb); else s.Bonus.Remove(bb); if (!s.On) { s.On = true; RefrescarPiezas(); } PedirGuardar(); };
                        chips.Children.Add(t);
                    }
                }
                if (chips.Children.Count > 0) c.Children.Add(chips);
                var nota = "";
                if (p.EsArma) nota = p.Rarezas.Count > 0 ? "Sin rareza marcada vale cualquiera. Las armas no tienen bonus ni Prismatic." : "";
                else if (!p.Prismatic) nota = "Sin bonus ni Prismatic: siempre sale igual";
                else if (!p.Bonus.Contains("CritChanceRating")) nota = "No puede salir con Critical (ya lo trae fijo)";
                // notas largas como tooltip para que la tarjeta sea baja; la de "siempre sale igual" no ocupa sitio extra
                if (nota != "" && chips.Children.Count > 0) { chips.ToolTip = nota; nota = ""; }
                if (nota != "")
                {
                    var n = T(nota, 11, TENUE, FontWeights.Normal); n.TextWrapping = TextWrapping.Wrap; n.TextTrimming = TextTrimming.None; n.Margin = new Thickness(0, chips.Children.Count > 0 ? 0 : 6, 0, 0); c.Children.Add(n);
                }

                var card = new ToggleButton { Content = g, Style = Est("Carta"), IsChecked = s.On, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(10, 9, 12, 3) };
                marca.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("IsChecked") { Source = card, Converter = new ConvSiNo(ACENTO, Brushes.Transparent) });
                marca.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("IsChecked") { Source = card, Converter = new ConvSiNo(ACENTO, Br("#4A5263")) });
                check.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsChecked") { Source = card, Converter = new ConvSiNo(Visibility.Visible, Visibility.Hidden) });
                chips.SetBinding(UIElement.OpacityProperty, new System.Windows.Data.Binding("IsChecked") { Source = card, Converter = new ConvSiNo(1.0, 0.45) });
                ico.SetBinding(UIElement.OpacityProperty, new System.Windows.Data.Binding("IsChecked") { Source = card, Converter = new ConvSiNo(1.0, 0.6) });
                if (pr != null) pr.SetBinding(UIElement.OpacityProperty, new System.Windows.Data.Binding("IsChecked") { Source = card, Converter = new ConvSiNo(1.0, 0.45) });
                card.ToolTip = Preview(pz, null); PreviewAlLado(card);
                // al marcar sube arriba con las seleccionadas; al desmarcar vuelve a su sitio
                card.Click += (o, e) => { s.On = card.IsChecked == true; PedirGuardar(); Dispatcher.BeginInvoke(new Action(FiltrarPiezas), DispatcherPriority.Background); };
                listaPiezas.Children.Add(card);
                cartasPiezas.Add(new KeyValuePair<Pieza, ToggleButton>(pz, card));
            }
            FiltrarPiezas();
            ActualizarResumen();
        }

        static string SubtituloPieza(Pieza p)
        {
            if (p.EsArma)
                return Txt.De(Txt.Arma, p.Tipo) + " · " + Txt.De(Txt.FaccionNombre, p.Faccion) + (string.IsNullOrEmpty(p.Afinidad) ? "" : " · " + Txt.De(Txt.Afinidad, p.Afinidad));
            return Txt.De(Txt.Tipo, p.Tipo) + " · " + Txt.De(Txt.FaccionNombre, p.Faccion);
        }

        // ---- probabilidades
        // El cache baraja su tabla de botin (todas las entradas con el mismo peso, solo las de la clase
        // del alt) y propone las maxItems=2 primeras: dos piezas distintas, sin repetir.
        // Cada pieza propuesta cumple el filtro con: bonus (1 de los posibles) x Prismatic (10 %) x rareza (armas).
        double Exito(Pieza p)
        {
            var s = SelDe(p.Id); if (!s.On) return 0;
            double q = 1;
            if (s.Pris && p.Prismatic) q *= PRISMATIC;
            if (p.EsArma) q *= p.ProbRareza(s.RarezaMin);
            var bs = s.Bonus.Count(b => p.Bonus.Contains(b));
            if (bs > 0 && p.Bonus.Count > 0) q *= (double)bs / p.Bonus.Count;
            return q;
        }
        int Propuestas(int n) { return Math.Min(2, n); }
        // probabilidad de que una pieza concreta salga (como la quieres) en un run
        double ProbPieza(Pieza p)
        {
            int n = PiezasClase.Count(); if (n == 0) return 0;
            return (double)Propuestas(n) / n * Exito(p);
        }
        // probabilidad de que un run traiga al menos una pieza objetivo (exacta, sin reemplazo)
        double ProbIntento()
        {
            var todas = PiezasClase.ToList();
            int n = todas.Count; if (n == 0) return 0;
            var fallo = todas.Select(p => 1 - Exito(p)).ToList();
            if (Propuestas(n) == 1) return 1 - fallo.Average();
            double S = fallo.Sum(), S2 = fallo.Sum(f => f * f);
            return 1 - (S * S - S2) / (n * (double)(n - 1));
        }
        static string Pct(double p)
        {
            var v = p * 100;
            return v.ToString(v >= 10 ? "0" : v >= 1 ? "0.0" : v >= 0.1 ? "0.00" : "0.000", Cultura) + " %";
        }
        static string UnoDe(double p) { return p <= 0 ? "—" : "1 de " + Math.Max(1, Math.Round(1 / p)).ToString("N0", Cultura); }
        // runs necesarios para tener una probabilidad c de haberlo conseguido
        static double RunsPara(double p, double c) { return p >= 1 ? 1 : Math.Max(1, Math.Ceiling(Math.Log(1 - c) / Math.Log(1 - p))); }

        Border PanelProbabilidad()
        {
            // franja horizontal: [probabilidad grande] | [reparto por pieza] | [50/90/99 %]
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto), MinWidth = 210 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 160 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var izq = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            izq.Children.Add(T("PROBABILIDAD POR RUN", 11, TENUE, FontWeights.SemiBold));
            probGrande = T("—", 24, TEXTO, FontWeights.Bold); probGrande.Margin = new Thickness(0, 2, 0, 0);
            izq.Children.Add(probGrande);
            probSub = T("", 12, Br("#B9A8FF"), FontWeights.SemiBold);
            izq.Children.Add(probSub);
            g.Children.Add(izq);

            Func<int, Border> separador = col =>
            {
                var sp = new Border { Width = 1, Background = BORDE, Margin = new Thickness(20, 2, 20, 2) };
                Grid.SetColumn(sp, col); g.Children.Add(sp); return sp;
            };
            separador(1);

            // reparto: cuanto aporta cada pieza elegida (barra apilada + icono con su %)
            var med = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            probTitulo = T("", 11, TENUE, FontWeights.SemiBold);
            med.Children.Add(probTitulo);
            var fondoBarra = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Br("#262B36"), Margin = new Thickness(0, 8, 0, 0), ClipToBounds = true };
            probBarra = new Grid(); fondoBarra.Child = probBarra;
            med.Children.Add(fondoBarra);
            probLeyenda = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            med.Children.Add(probLeyenda);
            Grid.SetColumn(med, 2); g.Children.Add(med);

            separador(3);
            probHitos = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(probHitos, 4); g.Children.Add(probHitos);

            var b = Tarjeta(g, new Thickness(18, 10, 4, 10));
            b.Margin = new Thickness(0, 12, 0, 0);
            return b;
        }

        // progreso compacto (arriba a la derecha, junto a los chips de sistema);
        // la explicacion larga va en el tooltip
        Border PanelProgreso()
        {
            var prog = new StackPanel();
            var cabP = new DockPanel();
            progDer = T("", 12, APAGADO, FontWeights.Bold); progDer.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(progDer, Dock.Right); cabP.Children.Add(progDer);
            progTitulo = new TextBlock { FontSize = 12, Foreground = APAGADO, TextTrimming = TextTrimming.CharacterEllipsis };
            cabP.Children.Add(progTitulo);
            prog.Children.Add(cabP);
            progPista = new Grid { Height = 6, Margin = new Thickness(0, 5, 0, 0) };
            progPista.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Br("#262B36") });
            progRelleno = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            progPista.Children.Add(progRelleno);
            // al cambiar de tamaño solo se redibuja el ancho (sin recalcular la seleccion)
            progPista.SizeChanged += (s, e) => AnchoProgreso();
            prog.Children.Add(progPista);
            progNota = new TextBlock();   // fuera del arbol visual: su texto se usa como tooltip
            var b = Tarjeta(prog, new Thickness(14, 7, 14, 8));
            b.Width = 330; b.VerticalAlignment = VerticalAlignment.Center;
            progFila = b;
            return b;
        }

        // firma de la seleccion: si cambia, el progreso vuelve a 0
        string FirmaSeleccion()
        {
            return alijoSel + "|" + claseSel + "|" + string.Join(";", Elegidas.OrderBy(x => x.Id).Select(x =>
            {
                var sb = SelDe(x.Id);
                return x.Id + ":" + sb.Pris + ":" + sb.RarezaMin + ":" + string.Join(",", sb.Bonus.OrderBy(k => k));
            }));
        }

        static string AhoraTs() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }

        void ActualizarProgreso()
        {
            if (progFila == null || alijos.Count == 0 || cargando) return;
            var ruta = Path.Combine(dirBot, "progreso.json");
            if (progFirma == null)
            {
                var o = J.Leer(ruta);
                progFirma = J.S(o, "firma"); progDesde = J.S(o, "desde");
            }
            var firma = FirmaSeleccion();
            if (firma != progFirma || progDesde == "")
            {
                progFirma = firma; progDesde = AhoraTs();
                try { J.Escribir(ruta, new Dictionary<string, object> { { "firma", progFirma }, { "desde", progDesde } }); } catch { }
            }
            var p = ProbIntento();
            if (p <= 0) { progFila.Visibility = Visibility.Collapsed; return; }
            progFila.Visibility = Visibility.Visible;

            // runs de este cache desde el cambio de seleccion (o desde el ultimo objetivo conseguido)
            var desde = progDesde;
            // solo runs de la clase seleccionada (todas sus piezas son de esa clase)
            var deClase = new HashSet<string>(PiezasClase.Select(x => x.Id));
            var mias = intentos.Where(i => string.CompareOrdinal(J.S(i, "ts"), desde) > 0
                && (J.S(i, "alijo") == "" ? alijoSel == "HM_Gear_Cache_35" : J.S(i, "alijo") == alijoSel)
                && J.A(i, "items").Length > 0 && J.A(i, "items").All(it => deClase.Contains(J.S(it, "id")))).ToList();
            int ultimoOk = mias.FindLastIndex(i => J.B(i, "hayObjetivo"));
            int k = mias.Count - (ultimoOk + 1);
            double esperadas = 1 / p;
            double frac = k / esperadas;
            double yaLoTendrian = 1 - Math.Pow(1 - p, k);

            progTitulo.Inlines.Clear();
            progTitulo.Inlines.Add(new System.Windows.Documents.Run("PROGRESO  ") { Foreground = TENUE, FontWeight = FontWeights.SemiBold, FontSize = 11 });
            progTitulo.Inlines.Add(new System.Windows.Documents.Run(k.ToString("N0", Cultura)) { Foreground = TEXTO, FontWeight = FontWeights.Bold });
            progTitulo.Inlines.Add(new System.Windows.Documents.Run(" de " + Math.Round(esperadas).ToString("N0", Cultura) + " runs esperadas"));
            progDer.Text = (frac * 100).ToString("0", Cultura) + " %";

            Brush color; string nota;
            if (k == 0) { color = VERDE; nota = ultimoOk >= 0 ? "¡Objetivo conseguido! El contador vuelve a empezar." : "Empieza a contar con la selección actual."; }
            else if (frac < 1) { color = VERDE; nota = "Con " + k.ToString("N0", Cultura) + " runs, el " + Pct(yaLoTendrian) + " de la gente ya lo habría conseguido."; }
            else { color = AMBAR; nota = "Por encima de lo esperado (+" + (k - Math.Round(esperadas)).ToString("N0", Cultura) + " runs) · el " + Pct(yaLoTendrian) + " ya lo tendría. Cada run sigue siendo " + Pct(p) + "."; }
            progRelleno.Background = color;
            progDer.Foreground = frac >= 1 ? AMBAR : TEXTO;
            progNota.Text = nota;
            progFila.ToolTip = nota + "\nSe reinicia al cambiar la selección o al conseguir un objetivo.";
            progFrac = frac; progK = k;
            AnchoProgreso();
        }

        double progFrac; int progK;
        void AnchoProgreso()
        {
            if (progPista == null) return;
            double ancho = progPista.ActualWidth;
            progRelleno.Width = ancho <= 0 ? 0 : Math.Max(progK > 0 ? 8 : 0, Math.Min(1, progFrac) * ancho);
        }

        string firmaResumen = "";
        void ActualizarResumen()
        {
            if (probGrande == null || listaPiezas == null) return;
            if (!cargando) ActualizarProgreso();
            var p = ProbIntento();
            var seg = mediaSeg > 0 ? mediaSeg : SEG_INTENTO;
            var elegidas = Elegidas;
            if (tiles.ContainsKey("prob"))
            {
                tiles["prob"].Text = UnoDe(p);
                tilesSub["prob"].Text = p <= 0 ? "elige alguna pieza" : Pct(p) + " · ≈ " + Duracion(seg / p) + " de media";
            }
            foreach (var kv in probPieza)
            {
                var pz = PiezasClase.FirstOrDefault(x => x.Id == kv.Key);
                var q = pz == null ? 0 : ProbPieza(pz);
                kv.Value.Text = q > 0 ? Pct(q) + " · " + UnoDe(q) : "";
            }
            int n = PiezasClase.Count();
            var firma = p.ToString("R") + "|" + Math.Round(seg) + "|" + string.Join(",", elegidas.Select(x => x.Id)) + "|" + listaPiezas.Children.Count;
            if (firma == firmaResumen) return;
            firmaResumen = firma;
            probTitulo.Text = n == 0 ? "" : "el cache propone " + Propuestas(n) + " de " + n + " piezas";
            probBarra.Children.Clear(); probBarra.ColumnDefinitions.Clear(); probLeyenda.Children.Clear(); probHitos.Children.Clear();
            if (p <= 0)
            {
                probGrande.Text = "—"; probGrande.Foreground = TENUE;
                probSub.Text = elegidas.Count == 0 ? "marca alguna pieza" : "";
                ((Border)probBarra.Parent).Visibility = Visibility.Collapsed;
                return;
            }
            ((Border)probBarra.Parent).Visibility = Visibility.Visible;
            probGrande.Text = Pct(p); probGrande.Foreground = TEXTO;
            probSub.Text = UnoDe(p) + " runs  ·  ≈ " + Duracion(seg / p) + " de media";
            // barra apilada: que parte de tu probabilidad pone cada pieza elegida
            var aportes = elegidas.Select(x => new { P = x, Q = ProbPieza(x) }).Where(x => x.Q > 0).OrderByDescending(x => x.Q).ToList();
            double suma = aportes.Sum(x => x.Q);
            foreach (var a in aportes)
            {
                probBarra.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(a.Q / suma, GridUnitType.Star) });
                var col = a.P.EsArma ? Txt.De(Txt.ColorRareza, "Epic") : ColorFaccion(a.P.Faccion);
                var seg2 = new Border { Background = Br(col), Margin = new Thickness(0, 0, 2, 0), ToolTip = a.P.Nombre + ": " + Pct(a.Q) + " por run" };
                Grid.SetColumn(seg2, probBarra.ColumnDefinitions.Count - 1); probBarra.Children.Add(seg2);
            }
            int visibles = aportes.Count > 4 ? 3 : aportes.Count;
            foreach (var a in aportes.Take(visibles))
            {
                var col = a.P.EsArma ? Txt.De(Txt.ColorRareza, "Epic") : ColorFaccion(a.P.Faccion);
                var chip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0),
                    ToolTip = a.P.Nombre + ": " + Pct(a.Q) + " por run (" + UnoDe(a.Q) + ") · " + (100 * a.Q / suma).ToString("0", Cultura) + " % de tus opciones" };
                chip.Children.Add(Icono(a.P.Id, 24, col));
                var tq = T(Pct(a.Q), 12, TEXTO, FontWeights.SemiBold); tq.Margin = new Thickness(6, 0, 0, 0); tq.VerticalAlignment = VerticalAlignment.Center;
                chip.Children.Add(tq);
                probLeyenda.Children.Add(chip);
            }
            if (aportes.Count > visibles)
            {
                var resto = aportes.Skip(visibles).ToList();
                var mas = T("+" + resto.Count + " más · " + Pct(resto.Sum(x => x.Q)), 12, APAGADO, FontWeights.SemiBold); mas.VerticalAlignment = VerticalAlignment.Center;
                mas.ToolTip = string.Join("\n", resto.Select(x => x.P.Nombre + ": " + Pct(x.Q)));
                probLeyenda.Children.Add(mas);
            }
            foreach (var c in new[] { 0.5, 0.9, 0.99 })
            {
                var runs = RunsPara(p, c);
                var h = new StackPanel { Margin = new Thickness(0, 0, 22, 0) };
                var t1 = new TextBlock { FontSize = 11.5, Foreground = APAGADO };
                t1.Inlines.Add(new System.Windows.Documents.Run((c * 100).ToString("0", Cultura) + " % ") { Foreground = TEXTO, FontWeight = FontWeights.SemiBold });
                t1.Inlines.Add(new System.Windows.Documents.Run("de tenerla en"));
                h.Children.Add(t1);
                h.Children.Add(T(runs.ToString("N0", Cultura) + " runs", 13.5, TEXTO, FontWeights.SemiBold));
                h.Children.Add(T("≈ " + Duracion(runs * seg), 11, TENUE, FontWeights.Normal));
                probHitos.Children.Add(h);
            }
        }
        static readonly CultureInfo Cultura = new CultureInfo("es-ES");

        // ------------------------------------------------ refresco periodico
        object est; bool corriendo; DateTime lanzado = DateTime.MinValue;
        long tamIntentos = -1, tamLog = -1; List<object> intentos = new List<object>();
        double mediaSeg; double ultimoFinVisto = -1; int tick;
        bool juegoAbierto; string estadoMod = "";

        static bool PidVivo(int pid)
        {
            if (pid <= 0) return false;
            try { var p = Process.GetProcessById(pid); return !p.HasExited; } catch { return false; }
        }
        static double Ahora() { return (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; }
        static string Duracion(double s)
        {
            if (s < 0) s = 0;
            var t = TimeSpan.FromSeconds(s);
            if (t.TotalHours >= 1) return ((int)t.TotalHours) + " h " + t.Minutes.ToString("00") + " min";
            if (t.TotalMinutes >= 1) return t.Minutes + " min " + t.Seconds.ToString("00") + " s";
            return t.Seconds + " s";
        }
        static string Reloj(double s)
        {
            if (s < 0) s = 0; var t = TimeSpan.FromSeconds(s);
            return ((int)t.TotalHours).ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        void Refrescar()
        {
            tick++;
            est = J.Leer(Path.Combine(dirBot, "estado_bot.json"));
            int pid = (int)J.D(est, "pid", 0);
            corriendo = J.B(est, "activo") && PidVivo(pid);
            bool arrancando = !corriendo && (DateTime.Now - lanzado).TotalSeconds < 8;
            bool parando = corriendo && File.Exists(Path.Combine(dirBot, "PARAR"));
            bool bloqueado = File.Exists(Path.Combine(dirBot, "ALIJO_FUERA"));
            int salida = (int)J.D(est, "salida", -1);

            if (tick % 4 == 1) { juegoAbierto = Process.GetProcessesByName("Farever").Length > 0; }
            if (tick % 20 == 1) { estadoMod = EstadoMod(); requisitos = Requisitos(); }
            if (tick % 4 == 1) PintarJuego();

            // pastilla de estado
            string pt; Brush pc;
            if (arrancando) { pt = "Arrancando…"; pc = CIAN; }
            else if (parando) { pt = "Parando tras este intento"; pc = AMBAR; }
            else if (corriendo) { pt = "En marcha"; pc = VERDE; }
            else if (salida == 10) { pt = "¡Objetivo!"; pc = VERDE; }
            else if (salida == 1) { pt = "Error"; pc = ROJO; }
            else if (J.B(est, "activo") && !PidVivo(pid)) { pt = "Interrumpido"; pc = AMBAR; }
            else { pt = "Detenido"; pc = Br("#3A4150"); }
            pillTxt.Text = pt; pill.Background = pc;
            var fase = J.S(est, "fase");
            txtFase.Text = corriendo || arrancando ? (fase == "" ? "Preparando…" : fase) : (fase == "" ? "Listo para empezar" : fase);
            if (corriendo)
            {
                var fd = J.D(est, "faseDesde", 0);
                txtFaseSub.Text = "Intento " + J.D(est, "intento", 0) + (fd > 0 ? " · " + Duracion(Ahora() - fd) + " en esta fase" : "");
            }
            else txtFaseSub.Text = bloqueado ? "Bloqueado: revisa el cache" : (salida == 10 ? "Elige la pieza en la ventana del juego" : "");

            btnIniciar.IsEnabled = !corriendo && !arrancando && !bloqueado;
            btnParar.IsEnabled = corriendo && !parando;
            btnPararYa.IsEnabled = corriendo;
            btnProbar.IsEnabled = !corriendo && !arrancando && juegoAbierto && !probando;
            ActualizarAplicar();
            if (reiniciarPendiente && parando) pillTxt.Text = "Reiniciando tras este intento";

            // sistema
            dotJuego.Fill = juegoAbierto ? VERDE : ROJO;
            txtJuego.Text = juegoAbierto ? "Juego abierto" : "Juego cerrado";
            dotMod.Fill = estadoMod == "ok" ? VERDE : estadoMod == "falta" ? ROJO : AMBAR;
            txtMod.Text = (estadoMod == "ok" ? "Mod al día" : estadoMod == "viejo" ? "Mod desactualizado" : estadoMod == "restos" ? "Mod antiguo instalado" : "Mod no instalado")
                + (estadoMod != "ok" && juegoAbierto ? " (cierra el juego)" : "");
            btnInstalar.Content = estadoMod == "viejo" ? "Actualizar mod" : estadoMod == "restos" ? "Quitar mod antiguo" : "Instalar mod";
            btnInstalar.Visibility = estadoMod != "ok" && !juegoAbierto ? Visibility.Visible : Visibility.Collapsed;

            // historial
            var ri = Path.Combine(dirBot, "intentos.jsonl");
            long ti = File.Exists(ri) ? new FileInfo(ri).Length : 0;
            if (ti != tamIntentos) { tamIntentos = ti; CargarIntentos(ri); PintarHistorial(); PintarStats(); }

            // log
            var rl = Path.Combine(dirBot, "bucle.log");
            long tl = File.Exists(rl) ? new FileInfo(rl).Length : 0;
            if (tl != tamLog) { tamLog = tl; PintarLog(rl, tl); }

            PintarBaldosas();
            CargarAnomalias();
            PintarBanner(bloqueado, salida);
        }

        string EstadoMod()
        {
            try
            {
                var nuestro = Path.Combine(raiz, @"mod\pkg\hlx\mods\mod-utils\mod-utils.hl");
                if (!File.Exists(MOD_HL)) return "falta";
                if (File.Exists(nuestro) && Hash(nuestro) != Hash(MOD_HL)) return "viejo";   // otra version (la de esta app manda)
                if (ModsAntiguos().Count > 0) return "restos";
                return "ok";
            }
            catch { return "ok"; }
        }

        // nombres que ha tenido el mod: si alguno sigue instalado, chocaria con Mod Utils
        static readonly string[] MODS_ANTIGUOS = { "cofre-watcher" };
        static List<string> ModsAntiguos()
        {
            return MODS_ANTIGUOS.Where(n => Directory.Exists(Path.Combine(JUEGO, @"hlx\mods\" + n))).ToList();
        }

        /** Version del mod que trae esta app (primera linea de su README: "Mod Utils (v0.20) ..."). */
        string VersionMod()
        {
            try
            {
                var l = File.ReadAllLines(Path.Combine(raiz, @"mod\pkg\hlx\mods\mod-utils\README.txt")).FirstOrDefault() ?? "";
                var m = System.Text.RegularExpressions.Regex.Match(l, @"\(v([\d.]+)\)");
                return m.Success ? m.Groups[1].Value : "?";
            }
            catch { return "?"; }
        }
        const string VERSION_APP = "1.2";
        static string Hash(string f)
        {
            using (var s = File.OpenRead(f)) using (var h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(s));
        }

        void CargarIntentos(string ruta)
        {
            intentos.Clear();
            CargarJsonl(ruta, intentos);
        }

        static void CargarJsonl(string ruta, List<object> intentos)
        {
            try
            {
                using (var fs = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string l;
                    while ((l = sr.ReadLine()) != null) { var o = J.Parse(l); if (o != null) intentos.Add(o); }
                }
            }
            catch { }
        }

        List<object> IntentosSesion()
        {
            var s = J.S(est, "sesion");
            return s == "" ? new List<object>() : intentos.Where(i => J.S(i, "sesion") == s).ToList();
        }

        void PintarBaldosas()
        {
            var ses = IntentosSesion();
            double ini = J.D(est, "inicio", 0), fin = J.D(est, "fin", 0);
            double trans = ini > 0 ? ((corriendo || fin <= 0) ? Ahora() - ini : fin - ini) : 0;
            if (!corriendo && fin <= 0 && !J.B(est, "activo")) trans = 0;
            tiles["tiempo"].Text = ini > 0 ? Reloj(trans) : "00:00:00";
            tilesSub["tiempo"].Text = ini > 0 ? "desde " + Fecha(ini).ToString("HH:mm") : "";
            int max = (int)J.D(est, "maximo", 0);
            tiles["intentos"].Text = ses.Count.ToString();
            tilesSub["intentos"].Text = corriendo ? ("en curso: #" + J.D(est, "intento", 0) + (max > 0 ? " de " + max : "")) : (max > 0 ? "límite " + max : "");
            var alt = J.S(est, "alt");
            tiles["alt"].Text = alt == "" ? "—" : alt;
            var alts = J.A(est, "alts").Select(a => Convert.ToString(a)).ToArray();
            tilesSub["alt"].Text = alts.Length > 0 ? "en la cuenta: " + string.Join(", ", alts) : "";
            var durs = ses.Select(i => J.D(i, "dur", 0)).Where(d => d > 0).ToList();
            if (durs.Count == 0) durs = intentos.Select(i => J.D(i, "dur", 0)).Where(d => d > 0).ToList();
            mediaSeg = durs.Count > 0 ? durs.Average() : 0;
            tiles["media"].Text = mediaSeg > 0 ? mediaSeg.ToString("0.0", Cultura) + " s" : "—";
            tilesSub["media"].Text = durs.Count > 0 ? "sobre " + durs.Count + " intentos" : "";
            tiles["hora"].Text = trans > 60 && ses.Count > 0 ? (ses.Count / (trans / 3600)).ToString("0", Cultura) : (mediaSeg > 0 ? (3600 / mediaSeg).ToString("0", Cultura) : "—");
            tilesSub["hora"].Text = trans > 60 && ses.Count > 0 ? "ritmo real" : (mediaSeg > 0 ? "ritmo esperado" : "");
            int cerca = ses.Sum(i => J.A(i, "items").Count(it => J.B(it, "cerca")));
            tiles["cerca"].Text = cerca.ToString();
            tilesSub["cerca"].Text = "todo bien menos el bonus";
            int objs = intentos.Count(i => J.B(i, "hayObjetivo"));
            tiles["total"].Text = intentos.Count.ToString("N0", Cultura);
            tilesSub["total"].Text = objs == 1 ? "1 objetivo conseguido" : objs + " objetivos conseguidos";
            ActualizarResumen();

            // ultimo intento
            var u = intentos.Count > 0 ? intentos[intentos.Count - 1] : null;
            if (u != ultimoPintado)
            {
                ultimoPintado = u;
                ultimoItems.Children.Clear();
                if (u == null) { ultimoCab.Text = "Último intento · aún no hay ninguno"; }
                else
                {
                    ultimoCab.Text = "Último intento  ·  " + J.S(u, "ts") + "  ·  alt " + J.S(u, "alt") + (J.D(u, "dur", 0) > 0 ? "  ·  " + J.D(u, "dur", 0).ToString("0", Cultura) + " s" : "");
                    foreach (var it in J.A(u, "items")) ultimoItems.Children.Add(TarjetaItem(it));
                }
            }
        }
        object ultimoPintado = new object();

        static DateTime Fecha(double epoch) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch).ToLocalTime(); }

        Pieza BuscarPieza(string id)
        {
            foreach (var a in alijos) foreach (var p in a.Piezas) if (p.Id == id) return p;
            return null;
        }

        // ------------------------------------------------ preview flotante (tooltip estilo juego)
        // it == null: pieza tal cual (panel izquierdo); it != null: el objeto que salio en un roll
        ToolTip Preview(Pieza p, object it)
        {
            var tt = new ToolTip { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
                HasDropShadow = false, Placement = PlacementMode.Relative, IsHitTestVisible = false };
            tt.Opened += (s, e) => { if (tt.Content == null) tt.Content = PreviewContenido(p, it); };
            return tt;
        }
        // tarjetas de pieza: la preview sale fija al lado derecho de la tarjeta (sobre el panel de la derecha),
        // asi nunca tapa la casilla ni los chips. WPF la pasa a la izquierda solo si no cabe en ese monitor.
        static void PreviewAlLado(FrameworkElement el)
        {
            ToolTipService.SetInitialShowDelay(el, 350);
            ToolTipService.SetShowDuration(el, 600000);
            ToolTipService.SetBetweenShowDelay(el, 0);
            var tt = el.ToolTip as ToolTip; if (tt == null) return;
            tt.Placement = PlacementMode.Right; tt.PlacementTarget = el;
            tt.HorizontalOffset = 14; tt.VerticalOffset = 0;
        }
        // la preview sigue al cursor mientras esta encima del elemento (y se da la vuelta en los bordes de la pantalla)
        static void PreviewTiempos(FrameworkElement el)
        {
            ToolTipService.SetInitialShowDelay(el, 250);
            ToolTipService.SetShowDuration(el, 600000);
            ToolTipService.SetBetweenShowDelay(el, 0);
            Action<Point> mover = pos =>
            {
                var tt = el.ToolTip as ToolTip; if (tt == null) return;
                tt.Placement = PlacementMode.Relative; tt.PlacementTarget = el;
                double w = tt.ActualWidth > 0 ? tt.ActualWidth : 350, h = tt.ActualHeight > 0 ? tt.ActualHeight : 380;
                double x = pos.X + 18, y = pos.Y + 18;
                try
                {
                    var src = PresentationSource.FromVisual(el);
                    if (src != null && src.CompositionTarget != null)
                    {
                        var pant = src.CompositionTarget.TransformFromDevice.Transform(el.PointToScreen(pos));
                        var area = SystemParameters.WorkArea;
                        if (pant.X + 18 + w > area.Right) x = pos.X - w - 6;
                        if (pant.Y + 18 + h > area.Bottom) y = Math.Max(pos.Y - h - 6, pos.Y - (pant.Y - area.Top));
                    }
                }
                catch { }
                tt.HorizontalOffset = x; tt.VerticalOffset = y;
            };
            el.MouseMove += (s, e) => mover(e.GetPosition(el));
            el.ToolTipOpening += (s, e) => mover(Mouse.GetPosition(el));
        }

        FrameworkElement PreviewContenido(Pieza p, object it)
        {
            bool roll = it != null;
            string rar = roll ? RarezaDe(it, p) : (p.EsArma ? "" : p.Rareza);
            string col = rar != "" ? ColorRar(rar) : (p.EsArma ? ColorRar("Epic") : "#8A93A6");
            bool pris = roll && J.B(it, "prismatic"), flawless = roll && J.B(it, "flawless");
            var s = new StackPanel { Width = 300 };

            // cabecera: icono + nombre + tipo
            var cab = new DockPanel();
            var ico = Icono(p.Id, 68, col); ico.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(ico, Dock.Left); cab.Children.Add(ico);
            var tit = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var nom = T(p.Nombre, 15, Br(Aclarar(col, 0.35)), FontWeights.Bold); nom.TextWrapping = TextWrapping.Wrap; nom.TextTrimming = TextTrimming.None;
            tit.Children.Add(nom);
            tit.Children.Add(T(SubtituloPieza(p), 12, APAGADO, FontWeights.Normal));
            var etiquetas = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (rar != "") etiquetas.Children.Add(InsigniaRareza(rar));
            if (pris) etiquetas.Children.Add(Insignia("◆ Prismatic", PRISMA, Br("#151020")));
            else if (roll && !p.EsArma && p.Prismatic) etiquetas.Children.Add(Insignia("No Prismatic", Br("#262B36"), APAGADO));
            if (flawless) etiquetas.Children.Add(Insignia("Flawless", Tinte(CIAN, 50), CIAN));
            if (etiquetas.Children.Count > 0) tit.Children.Add(etiquetas);
            cab.Children.Add(tit);
            s.Children.Add(cab);

            Action separador = () => s.Children.Add(new Border { Height = 1, Background = Tinte(Br(col), 60), Margin = new Thickness(0, 12, 0, 10) });
            Action<string, string, Brush, Brush> linea = (val, nombre, cv, cn) =>
            {
                var f = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var v = T(val, 13.5, cv, FontWeights.SemiBold); v.MinWidth = 52;
                DockPanel.SetDock(v, Dock.Left); f.Children.Add(v);
                f.Children.Add(T(nombre, 13, cn, FontWeights.Normal));
                s.Children.Add(f);
            };

            if (p.EsArma)
            {
                separador();
                s.Children.Add(T(roll ? "Rareza de este roll" : "Rareza al salir del cache", 11, TENUE, FontWeights.SemiBold));
                if (roll)
                {
                    var r = J.S(it, "rareza");
                    linea(r == "" ? "?" : Txt.De(Txt.Rareza, r), "", Br(r == "" ? "#8A93A6" : ColorRar(r)), APAGADO);
                }
                else
                    foreach (var r in p.Rarezas)
                        linea((r.Value * 100).ToString(r.Value < 0.1 ? "0.0" : "0", Cultura) + " %", Txt.De(Txt.Rareza, r.Key), Br(ColorRar(r.Key)), APAGADO);
                var nota = T("Las armas no tienen bonus de infusión ni Prismatic.", 11, TENUE, FontWeights.Normal);
                nota.TextWrapping = TextWrapping.Wrap; nota.TextTrimming = TextTrimming.None; nota.Margin = new Thickness(0, 10, 0, 0);
                s.Children.Add(nota);
            }
            else
            {
                // stats base
                var stats = flawless && p.StatsFlawless.Count > 0 ? p.StatsFlawless : p.Stats;
                if (stats.Count > 0)
                {
                    separador();
                    // mismo orden y colores que el tooltip del juego: Armor, Vitality, primario, ratings
                    var orden = stats.Where(kv => kv.Key == "Armor")
                        .Concat(stats.Where(kv => kv.Key == "Vitality"))
                        .Concat(stats.Where(kv => kv.Key != "Armor" && kv.Key != "Vitality"));
                    foreach (var kv in orden)
                        linea("+" + kv.Value.ToString("N0", Cultura), kv.Key, STAT_VAL, STAT_NOM);
                }
                var bonusVals = flawless && p.BonusValFlawless.Count > 0 ? p.BonusValFlawless : p.BonusVal;
                if (roll)
                {
                    // bonus de infusion que ha salido en este roll
                    var b = J.S(it, "bonus");
                    if (b != "")
                    {
                        separador();
                        s.Children.Add(T("Infusion bonus (" + Txt.De(Txt.FaccionNombre, p.Faccion) + ")", 12, Br("#B9A8FF"), FontWeights.SemiBold));
                        int bv; bonusVals.TryGetValue(b, out bv);
                        var sb = SelDe(p.Id);
                        bool bueno = sb.On && sb.Bonus.Contains(b);
                        var fila = new Border { Background = Tinte(ACENTO, 40), BorderBrush = Tinte(ACENTO, (byte)(bueno ? 200 : 90)), BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 6, 0, 0) };
                        var fp = new DockPanel();
                        var v = T(bv > 0 ? "+" + bv : "+?", 14, STAT_VAL, FontWeights.Bold); v.MinWidth = 52;
                        DockPanel.SetDock(v, Dock.Left); fp.Children.Add(v);
                        if (bueno) { var ok = T("✓ el que buscas", 11.5, VERDE, FontWeights.SemiBold); DockPanel.SetDock(ok, Dock.Right); ok.VerticalAlignment = VerticalAlignment.Center; fp.Children.Add(ok); }
                        fp.Children.Add(T(Txt.De(Txt.BonusLargo, b), 13.5, STAT_NOM, FontWeights.SemiBold));
                        fila.Child = fp; s.Children.Add(fila);
                    }
                }
                else if (p.Bonus.Count > 0)
                {
                    separador();
                    s.Children.Add(T("Infusion bonus (" + Txt.De(Txt.FaccionNombre, p.Faccion) + ")", 12, Br("#B9A8FF"), FontWeights.SemiBold));
                    s.Children.Add(T("Sale uno al azar", 10.5, TENUE, FontWeights.Normal));
                    var sb = SelDe(p.Id);
                    foreach (var b in p.Bonus)
                    {
                        int bv; bonusVals.TryGetValue(b, out bv);
                        bool marcado = sb.Bonus.Contains(b);
                        linea("+" + bv, Txt.De(Txt.BonusLargo, b) + (marcado ? "  ★" : ""), marcado ? STAT_VAL : Tinte(STAT_VAL, 150), marcado ? STAT_NOM : APAGADO);
                    }
                    var pr = T("Prismatic: " + (PRISMATIC * 100).ToString("0", Cultura) + " % de las veces", 11.5, APAGADO, FontWeights.Normal);
                    pr.Margin = new Thickness(0, 8, 0, 0); s.Children.Add(pr);
                }
                else
                {
                    var n = T("Sin bonus de infusión ni Prismatic.", 11.5, TENUE, FontWeights.Normal); n.Margin = new Thickness(0, 10, 0, 0); s.Children.Add(n);
                }
                // pie como el del juego: clase (verde) / tipo (rosa), faccion / nivel
                separador();
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var izq = new StackPanel();
                izq.Children.Add(T(string.Join(", ", p.Clases.Select(c => Txt.De(Txt.Clase, c))), 12.5, CLASE_OK, FontWeights.SemiBold));
                izq.Children.Add(T(Txt.De(Txt.FaccionNombre, p.Faccion), 12, STAT_NOM, FontWeights.Normal));
                var der = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
                var tp = T(Txt.De(Txt.Tipo, p.Tipo), 12.5, TIPO_ROSA, FontWeights.SemiBold); tp.HorizontalAlignment = HorizontalAlignment.Right; der.Children.Add(tp);
                var lv = T("Level 35", 12, STAT_NOM, FontWeights.Normal); lv.HorizontalAlignment = HorizontalAlignment.Right; der.Children.Add(lv);
                Grid.SetColumn(der, 1); g.Children.Add(izq); g.Children.Add(der);
                s.Children.Add(g);
                var pie = T((flawless ? "Flawless · " : "") + "Stats calculados con la fórmula del juego", 10.5, TENUE, FontWeights.Normal);
                pie.TextWrapping = TextWrapping.Wrap; pie.TextTrimming = TextTrimming.None; pie.Margin = new Thickness(0, 12, 0, 0);
                s.Children.Add(pie);
            }

            var cc = (Color)ColorConverter.ConvertFromString(col);
            var fondo = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            fondo.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(16 + (cc.R - 16) * 0.16), (byte)(18 + (cc.G - 18) * 0.16), (byte)(24 + (cc.B - 24) * 0.16)), 0));
            fondo.GradientStops.Add(new GradientStop(Color.FromRgb(16, 18, 24), 0.45));
            fondo.Freeze();
            return new Border { Background = fondo, BorderBrush = Tinte(Br(col), 170), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 14, 16, 14), Child = s,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.55, Color = Colors.Black },
                Margin = new Thickness(4, 4, 14, 14) };
        }

        UIElement TarjetaItem(object it)
        {
            bool obj = J.B(it, "objetivo"), cerca = J.B(it, "cerca"), pris = J.B(it, "prismatic");
            var p = BuscarPieza(J.S(it, "id"));
            var s = new StackPanel();
            var cab = new DockPanel();
            if (obj || cerca)
            {
                var tag = Insignia(obj ? "OBJETIVO" : "CASI", obj ? VERDE : Tinte(AMBAR, 60), obj ? Br("#06210F") : AMBAR);
                tag.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(tag, Dock.Right); cab.Children.Add(tag);
            }
            var rar = RarezaDe(it, p);
            var colRar = ColorRar(rar);
            cab.Children.Add(T(J.S(it, "nombre"), 15, rar == "" ? TEXTO : Br(Aclarar(colRar, 0.45)), FontWeights.SemiBold));
            s.Children.Add(cab);
            s.Children.Add(T(p != null ? SubtituloPieza(p) : J.S(it, "id"), 12, APAGADO, FontWeights.Normal));
            var fila = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            if (p != null && (p.EsArma || !p.Prismatic))
            {
                fila.Children.Add(InsigniaRareza(J.S(it, "rareza")));
            }
            else
            {
                // rareza real del objeto (la que informa el mod) y si es Prismatic o no
                fila.Children.Add(InsigniaRareza(J.S(it, "rareza") != "" ? J.S(it, "rareza") : (p != null ? p.Rareza : "")));
                fila.Children.Add(pris ? Insignia("◆ Prismatic", PRISMA, Br("#151020")) : Insignia("No Prismatic", Br("#262B36"), APAGADO));
                var bonus = J.S(it, "bonus");
                var sb = SelDe(J.S(it, "id"));
                bool bonusBueno = sb.On && sb.Bonus.Contains(bonus);
                if (bonus != "") fila.Children.Add(Insignia(Txt.De(Txt.Bonus, bonus), bonusBueno ? Tinte(ACENTO, 70) : Br("#262B36"), bonusBueno ? Br("#C9BCFF") : TEXTO));
            }
            if (J.B(it, "flawless")) fila.Children.Add(Insignia("Flawless", Tinte(CIAN, 50), CIAN));
            if (J.S(it, "anomalia") != "")
            {
                var an = Insignia("⚠ Fuera de reglas", Br("#2E2350"), Br("#C9B6FF"));
                an.ToolTip = J.S(it, "anomalia");
                fila.Children.Add(an);
            }
            s.Children.Add(fila);
            var conIcono = new DockPanel();
            var ico = Icono(J.S(it, "id"), 52, rar == "" ? "#8A93A6" : colRar); ico.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(ico, Dock.Left); conIcono.Children.Add(ico); conIcono.Children.Add(s);
            var b = Tarjeta(conIcono, new Thickness(12, 10, 16, 10));
            b.Margin = new Thickness(0, 0, 12, 0);
            if (p != null) { b.ToolTip = Preview(p, it); PreviewTiempos(b); }
            // tarjeta tenida con el color de rareza del juego (azul Rare, morado Epic, dorado Legendary)
            if (rar != "")
            {
                var cc = (Color)ColorConverter.ConvertFromString(colRar);
                var baseC = ((SolidColorBrush)CARTA).Color;
                Func<double, Color> mezcla = k => Color.FromRgb((byte)(baseC.R + (cc.R - baseC.R) * k), (byte)(baseC.G + (cc.G - baseC.G) * k), (byte)(baseC.B + (cc.B - baseC.B) * k));
                var fondo = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                fondo.GradientStops.Add(new GradientStop(mezcla(0.28), 0));
                fondo.GradientStops.Add(new GradientStop(mezcla(0.10), 0.55));
                fondo.GradientStops.Add(new GradientStop(mezcla(0.04), 1));
                fondo.Freeze();
                b.Background = fondo;
                b.BorderBrush = Tinte(Br(colRar), 150);
            }
            if (obj) { b.BorderBrush = VERDE; b.BorderThickness = new Thickness(2); }
            else if (cerca) { b.BorderBrush = AMBAR; b.BorderThickness = new Thickness(1.5); }
            return b;
        }

        static string RarezaDe(object it, Pieza p)
        {
            var r = J.S(it, "rareza");
            if (r == "" && p != null && !p.EsArma) r = p.Rareza ?? "";   // el equipo tiene rareza fija
            return Txt.OrdenRareza.Contains(r) ? r : "";
        }
        static string ColorRar(string r) { var c = Txt.De(Txt.ColorRareza, r); return c.StartsWith("#") ? c : "#8A93A6"; }
        // mezcla un color con blanco (f = 0..1) para textos legibles sobre fondo oscuro
        static string Aclarar(string hex, double f)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            Func<byte, byte> m = v => (byte)(v + (255 - v) * f);
            return string.Format("#{0:X2}{1:X2}{2:X2}", m(c.R), m(c.G), m(c.B));
        }

        static Border InsigniaRareza(string r)
        {
            if (string.IsNullOrEmpty(r)) return Insignia("Rarity ?", Br("#262B36"), APAGADO);
            var c = Br(Txt.De(Txt.ColorRareza, r).StartsWith("#") ? Txt.De(Txt.ColorRareza, r) : "#B8C0D0");
            return Insignia(Txt.De(Txt.Rareza, r), Tinte(c, 45), c);
        }

        void PintarHistorial()
        {
            listaHist.Children.Clear();
            if (intentos.Count == 0)
            {
                var v = T("Aquí aparecerá cada intento: qué ha salido, con qué alt y si ha estado cerca.", 13, APAGADO, FontWeights.Normal);
                v.Margin = new Thickness(14); listaHist.Children.Add(v); return;
            }
            int desde = Math.Max(0, intentos.Count - 300);
            for (int i = intentos.Count - 1; i >= desde; i--)
            {
                var r = intentos[i];
                var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var n = T("#" + (i + 1), 12.5, TENUE, FontWeights.SemiBold); n.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(n);
                var ts = J.S(r, "ts"); var hora = ts.Length >= 19 ? ts.Substring(5, 11).Replace('-', '/') : ts;
                var h = T(hora, 12.5, APAGADO, FontWeights.Normal); h.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(h, 1); g.Children.Add(h);
                var a = Insignia(J.S(r, "alt"), Br("#262B36"), TEXTO); Grid.SetColumn(a, 2); a.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(a);
                var its = J.A(r, "items");
                for (int k = 0; k < its.Length && k < 2; k++)
                {
                    var c = ItemCompacto(its[k]); Grid.SetColumn(c, 3 + k); g.Children.Add(c);
                }
                var fila = new Border { Child = g, Padding = new Thickness(10, 7, 10, 7), CornerRadius = new CornerRadius(8) };
                if (J.B(r, "hayObjetivo")) fila.Background = Br("#14261E");
                else if (i % 2 == 0) fila.Background = Br("#1D212B");
                listaHist.Children.Add(fila);
            }
        }

        UIElement ItemCompacto(object it)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            bool obj = J.B(it, "objetivo"), cerca = J.B(it, "cerca"), pris = J.B(it, "prismatic");
            var pzi = BuscarPieza(J.S(it, "id"));
            var rar = RarezaDe(it, pzi);
            var ico = Icono(J.S(it, "id"), 26, rar == "" ? "#8A93A6" : ColorRar(rar));
            ico.Margin = new Thickness(0, 0, 8, 0); p.Children.Add(ico);
            if (pris) p.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = PRISMA, Margin = new Thickness(0, 0, 8, 0), RenderTransform = new RotateTransform(45, 4, 4) });
            var nombre = T(J.S(it, "nombre"), 12.5, obj ? VERDE : cerca ? AMBAR : rar != "" ? Br(Aclarar(ColorRar(rar), 0.4)) : TEXTO, obj || cerca ? FontWeights.SemiBold : FontWeights.Normal);
            nombre.MaxWidth = 230;
            p.Children.Add(nombre);
            var pz = BuscarPieza(J.S(it, "id"));
            TextBlock b;
            if (pz != null && pz.EsArma)
            {
                var r = J.S(it, "rareza");
                b = T("  " + (r == "" ? "?" : Txt.De(Txt.Rareza, r)), 12, Br(Txt.De(Txt.ColorRareza, r).StartsWith("#") ? Txt.De(Txt.ColorRareza, r) : "#8A93A6"), FontWeights.Normal);
            }
            else b = T("  " + Txt.De(Txt.Bonus, J.S(it, "bonus")), 12, APAGADO, FontWeights.Normal);
            p.Children.Add(b);
            if (pz != null) { p.ToolTip = Preview(pz, it); PreviewTiempos(p); p.Background = Brushes.Transparent; }
            if (J.S(it, "anomalia") != "")
            {
                var w = T("  ⚠", 12.5, Br("#C9B6FF"), FontWeights.Bold); w.ToolTip = J.S(it, "anomalia");
                p.Children.Add(w);
            }
            return p;
        }

        void PintarStats()
        {
            listaStats.Children.Clear();
            var datos = intentos.Where(i => J.S(i, "alijo") == "" ? alijoSel == "HM_Gear_Cache_35" : J.S(i, "alijo") == alijoSel).ToList();
            var items = datos.SelectMany(i => J.A(i, "items")).ToList();
            var tit = T(AlijoActual.Nombre + " · " + datos.Count + " intentos registrados", 13, TEXTO, FontWeights.SemiBold);
            tit.Margin = new Thickness(0, 4, 0, 4); listaStats.Children.Add(tit);
            if (items.Count == 0) { listaStats.Children.Add(T("Sin datos de este cache todavía.", 12.5, APAGADO, FontWeights.Normal)); return; }
            var conPris = items.Where(it => { var pz = BuscarPieza(J.S(it, "id")); return pz == null || pz.Prismatic; }).ToList();
            string resumen;
            if (conPris.Count > 0)
            {
                int npris = conPris.Count(it => J.B(it, "prismatic"));
                resumen = "Prismatic: " + npris + " de " + conPris.Count + " objetos (" + (100.0 * npris / conPris.Count).ToString("0.0", Cultura) + " %, esperado ≈ 10 %)";
            }
            else
            {
                var conR = items.Where(it => J.S(it, "rareza") != "").ToList();
                resumen = conR.Count == 0 ? "Rarezas: aún sin datos (hace falta el mod 0.18)"
                    : "Rarezas: " + string.Join(" · ", conR.GroupBy(it => J.S(it, "rareza")).OrderBy(g => Txt.OrdenRareza.IndexOf(g.Key))
                        .Select(g => Txt.De(Txt.Rareza, g.Key) + " " + g.Count()));
            }
            var res = T(resumen, 12.5, APAGADO, FontWeights.Normal);
            res.Margin = new Thickness(0, 0, 0, 12); listaStats.Children.Add(res);

            Comprobaciones(datos);

            var cab = FilaStats("Pieza", "Vistas", "Prismatic", "Cumple filtro", "Casi", true);
            listaStats.Children.Add(cab);
            var grupos = items.GroupBy(it => J.S(it, "id")).OrderByDescending(g => g.Count());
            foreach (var g in grupos)
            {
                var s = SelDe(g.Key);
                var pz = BuscarPieza(g.Key);
                bool arma = pz != null && pz.EsArma;
                int ok;
                if (arma)
                {
                    int imin = Txt.OrdenRareza.IndexOf(s.RarezaMin);
                    ok = s.RarezaMin == "" ? g.Count() : g.Count(it => Txt.OrdenRareza.IndexOf(J.S(it, "rareza")) >= imin);
                }
                else ok = s.Bonus.Count == 0 ? g.Count() : g.Count(it => s.Bonus.Contains(J.S(it, "bonus")));
                bool pr = pz == null || pz.Prismatic;
                var f = FilaStats(J.S(g.First(), "nombre") + (s.On ? "  ★" : ""), g.Count().ToString(),
                    pr ? g.Count(it => J.B(it, "prismatic")).ToString() : "—",
                    s.On ? ok.ToString() : "—", g.Count(it => J.B(it, "cerca")).ToString(), false);
                listaStats.Children.Add(f);
            }
            var nota = T("★ = pieza marcada como objetivo. Cumple filtro cuenta las veces que salió con uno de los bonus marcados (armaduras) o con la rareza mínima (armas).", 11.5, TENUE, FontWeights.Normal);
            nota.Margin = new Thickness(0, 10, 0, 0); nota.TextWrapping = TextWrapping.Wrap; listaStats.Children.Add(nota);
        }

        // ---------- ¿cuadra lo observado con lo calculado? (bondad de ajuste chi-cuadrado)

        /** Comprueba los intentos de este cache contra las reglas que usa la app para calcular
            la probabilidad: cuantas veces sale cada pieza, Prismatic al 10 %, bonus uniforme
            dentro de cada pieza y rarezas de las armas. */
        void Comprobaciones(List<object> datos)
        {
            var clase = new HashSet<string>(PiezasClase.Select(p => p.Id));
            int n = clase.Count;
            if (n == 0) return;
            // solo intentos de la clase actual (todas sus piezas son de esta clase)
            var ints = datos.Where(i => { var its = J.A(i, "items").ToList(); return its.Count > 0 && its.All(it => clase.Contains(J.S(it, "id"))); }).ToList();
            var items = ints.SelectMany(i => J.A(i, "items")).ToList();
            int N = ints.Count;
            if (N == 0) return;

            var caja = new StackPanel();
            var cabC = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var ayudaC = T("ⓘ", 13, APAGADO, FontWeights.Normal);
            ayudaC.ToolTip = "Compara lo que ha salido de verdad con las reglas que usa la app para calcular la probabilidad.\n" +
                "Prueba chi-cuadrado: \"Cuadra\" si la diferencia se explica por azar (p ≥ 0,01).\n" +
                "Con pocos intentos cualquier resultado es posible: espera a tener más datos antes de sacar conclusiones.";
            DockPanel.SetDock(ayudaC, Dock.Right); cabC.Children.Add(ayudaC);
            cabC.Children.Add(T("¿Cuadra con lo calculado?  ·  " + N + " intentos de " + Txt.De(Txt.Clase, claseSel), 12.5, TEXTO, FontWeights.SemiBold));
            caja.Children.Add(cabC);

            // 1) apariciones de cada pieza: cada una deberia salir en k/n de los intentos
            int k = Propuestas(n);
            var piezas = PiezasClase.ToList();
            var obsP = piezas.Select(p => (double)items.Count(it => J.S(it, "id") == p.Id)).ToArray();
            var espP = piezas.Select(p => N * (double)k / n).ToArray();
            var masV = piezas.Select((p, i) => new { p, d = obsP[i] - espP[i] }).OrderByDescending(x => Math.Abs(x.d)).First();
            FilaComprobacion(caja, "Piezas que salen",
                "cada pieza en " + k + " de cada " + n + " runs (" + espP[0].ToString("0.0", Cultura) + " veces esperadas)",
                "más desviada: " + masV.p.Nombre + " " + obsP[piezas.IndexOf(masV.p)] + " veces",
                obsP, espP, n - 1);

            // 2) Prismatic: 10 % de las piezas que pueden serlo
            var conPris = items.Where(it => { var pz = BuscarPieza(J.S(it, "id")); return pz != null && pz.Prismatic; }).ToList();
            if (conPris.Count > 0)
            {
                double np = conPris.Count(it => J.B(it, "prismatic"));
                FilaComprobacion(caja, "Prismatic",
                    "esperado " + (PRISMATIC * 100).ToString("0", Cultura) + " % → " + (conPris.Count * PRISMATIC).ToString("0.0", Cultura) + " de " + conPris.Count,
                    "salieron " + np + " (" + (100 * np / conPris.Count).ToString("0.0", Cultura) + " %)",
                    new[] { np, conPris.Count - np }, new[] { conPris.Count * PRISMATIC, conPris.Count * (1 - PRISMATIC) }, 1);
            }

            // 3) bonus de infusion: uniforme entre los posibles de cada pieza (se suman las piezas)
            var obsB = new List<double>(); var espB = new List<double>(); int dfB = 0, nB = 0;
            foreach (var p in piezas.Where(x => x.Bonus.Count > 1))
            {
                var its = items.Where(it => J.S(it, "id") == p.Id && J.S(it, "bonus") != "").ToList();
                if (its.Count == 0) continue;
                foreach (var b in p.Bonus) { obsB.Add(its.Count(it => J.S(it, "bonus") == b)); espB.Add(its.Count / (double)p.Bonus.Count); }
                dfB += p.Bonus.Count - 1; nB += its.Count;
            }
            if (nB > 0)
                FilaComprobacion(caja, "Bonus de infusión",
                    "cada bonus posible de una pieza con la misma probabilidad", nB + " bonus registrados",
                    obsB.ToArray(), espB.ToArray(), dfB);

            // 4) armas: reparto de rarezas segun la tabla del juego
            var armas = piezas.Where(p => p.EsArma && p.Rarezas.Count > 1).ToList();
            if (armas.Count > 0)
            {
                var rar = armas[0].Rarezas;
                var its = items.Where(it => armas.Any(a => a.Id == J.S(it, "id")) && J.S(it, "rareza") != "").ToList();
                if (its.Count > 0)
                    FilaComprobacion(caja, "Rarezas de armas",
                        string.Join(" · ", rar.Select(r => Txt.De(Txt.Rareza, r.Key) + " " + (r.Value * 100).ToString(r.Value < 0.1 ? "0.0" : "0", Cultura) + " %")),
                        string.Join(" · ", rar.Select(r => Txt.De(Txt.Rareza, r.Key) + " " + its.Count(it => J.S(it, "rareza") == r.Key))),
                        rar.Select(r => (double)its.Count(it => J.S(it, "rareza") == r.Key)).ToArray(),
                        rar.Select(r => its.Count * r.Value).ToArray(), rar.Count - 1);
            }

            var b2 = Tarjeta(caja, new Thickness(14, 10, 14, 10));
            b2.Margin = new Thickness(0, 0, 0, 14);
            listaStats.Children.Add(b2);
        }

        /** Una fila de comprobacion: nombre, regla, lo observado y el veredicto. */
        void FilaComprobacion(Panel caja, string nombre, string regla, string observado, double[] obs, double[] esp, int df)
        {
            // con esperados muy pequeños la prueba no es fiable: "pocos datos"
            bool pocos = esp.Length == 0 || esp.Count(e => e < 5) > esp.Length * 0.2 || esp.Any(e => e < 1);
            double chi = 0;
            for (int i = 0; i < obs.Length; i++) if (esp[i] > 0) chi += (obs[i] - esp[i]) * (obs[i] - esp[i]) / esp[i];
            double p = df > 0 ? ChiP(chi, df) : 1;
            string ver; Brush fondo, color;
            if (pocos) { ver = "Pocos datos"; fondo = Br("#262B36"); color = APAGADO; }
            else if (p >= 0.01) { ver = "✓ Cuadra"; fondo = Tinte(VERDE, 45); color = VERDE; }
            else if (p >= 0.001) { ver = "⚠ Se desvía"; fondo = Tinte(AMBAR, 45); color = AMBAR; }
            else { ver = "✗ No cuadra"; fondo = Tinte(ROJO, 45); color = ROJO; }

            var g = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var ins = Insignia(ver, fondo, color);
            ins.VerticalAlignment = VerticalAlignment.Center; ins.Margin = new Thickness(10, 0, 0, 0);
            ins.ToolTip = pocos ? "Hacen falta más intentos para que la comparación sea fiable."
                : "p = " + p.ToString(p < 0.001 ? "0.0000" : "0.000", Cultura) + "  (χ² = " + chi.ToString("0.0", Cultura) + ", " + df + " g.l.)\n" +
                  (p >= 0.01 ? "La diferencia con lo calculado es normal por azar." : "Diferencia mayor de lo esperable por azar: puede que el juego no siga esta regla.");
            DockPanel.SetDock(ins, Dock.Right); g.Children.Add(ins);
            var txt = new StackPanel();
            var l1 = new TextBlock { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
            l1.Inlines.Add(new System.Windows.Documents.Run(nombre) { Foreground = TEXTO, FontWeight = FontWeights.SemiBold });
            l1.Inlines.Add(new System.Windows.Documents.Run("   " + observado) { Foreground = APAGADO });
            txt.Children.Add(l1);
            var l2 = T(regla, 11, TENUE, FontWeights.Normal);
            txt.Children.Add(l2);
            g.Children.Add(txt);
            caja.Children.Add(g);
        }

        // p-valor de chi-cuadrado: Q(df/2, x/2) (funcion gamma incompleta regularizada superior)
        static double ChiP(double x, int df)
        {
            if (x <= 0) return 1;
            return GammaQ(df / 2.0, x / 2.0);
        }
        static double LnGamma(double z)
        {
            double[] c = { 76.18009172947146, -86.50532032941677, 24.01409824083091, -1.231739572450155, 0.1208650973866179e-2, -0.5395239384953e-5 };
            double x = z, y = z, t = x + 5.5;
            t -= (x + 0.5) * Math.Log(t);
            double s = 1.000000000190015;
            foreach (var ci in c) s += ci / ++y;
            return -t + Math.Log(2.5066282746310005 * s / x);
        }
        static double GammaQ(double a, double x)
        {
            if (x < a + 1)
            {
                // serie para P(a,x)
                double ap = a, sum = 1 / a, del = sum;
                for (int i = 0; i < 500; i++) { ap++; del *= x / ap; sum += del; if (Math.Abs(del) < Math.Abs(sum) * 1e-12) break; }
                return Math.Max(0, 1 - sum * Math.Exp(-x + a * Math.Log(x) - LnGamma(a)));
            }
            // fraccion continua para Q(a,x)
            double b = x + 1 - a, cc = 1 / 1e-300, d = 1 / b, h = d;
            for (int i = 1; i < 500; i++)
            {
                double an = -i * (i - a); b += 2;
                d = an * d + b; if (Math.Abs(d) < 1e-300) d = 1e-300;
                cc = b + an / cc; if (Math.Abs(cc) < 1e-300) cc = 1e-300;
                d = 1 / d; double del = d * cc; h *= del;
                if (Math.Abs(del - 1) < 1e-12) break;
            }
            return Math.Min(1, Math.Exp(-x + a * Math.Log(x) - LnGamma(a)) * h);
        }

        UIElement FilaStats(string a, string b, string c, string d, string e, bool cab)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foreach (var w in new[] { 80, 90, 120, 60 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            var vals = new[] { a, b, c, d, e };
            for (int i = 0; i < 5; i++)
            {
                var t = T(vals[i], cab ? 11.5 : 13, cab ? TENUE : (i == 0 ? TEXTO : APAGADO), cab ? FontWeights.SemiBold : FontWeights.Normal);
                if (i > 0) t.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(t, i); g.Children.Add(t);
            }
            return new Border { Child = g, Padding = new Thickness(6, 6, 6, 6), BorderBrush = BORDE, BorderThickness = new Thickness(0, 0, 0, cab ? 1 : 0) };
        }

        void PintarLog(string ruta, long tam)
        {
            try
            {
                using (var fs = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long desde = Math.Max(0, tam - 60000);
                    fs.Seek(desde, SeekOrigin.Begin);
                    var buf = new byte[tam - desde]; int n = fs.Read(buf, 0, buf.Length);
                    var txt = Encoding.UTF8.GetString(buf, 0, n);
                    if (desde > 0) { var k = txt.IndexOf('\n'); if (k >= 0) txt = txt.Substring(k + 1); }
                    bool alFinal = txtLog.VerticalOffset + txtLog.ViewportHeight >= txtLog.ExtentHeight - 30;
                    txtLog.Text = txt.TrimEnd();
                    if (alFinal) txtLog.ScrollToEnd();
                }
            }
            catch { }
        }

        string bannerClave = "";
        void PintarBanner(bool bloqueado, int salida)
        {
            double fin = J.D(est, "fin", 0);
            if (bloqueado)
            {
                MostrarBanner("ambar", "El cache puede haberse quedado fuera del stash",
                    "Un intento se cortó entre sacar y devolver el cache. Entra con el alt " + (J.S(est, "alt") == "" ? "" : J.S(est, "alt") + " ") +
                    "y comprueba que el cache vuelve a estar en el stash antes de seguir (la rotación podría borrar ese alt).",
                    "Ya está en el stash", () => { try { File.Delete(Path.Combine(dirBot, "ALIJO_FUERA")); } catch { } OcultarBanner(); });
                return;
            }
            if (!corriendo && salida == 10)
            {
                var obj = J.A(J.G(est, "objetivo"), "items").Where(i => J.B(i, "objetivo")).Select(i => J.S(i, "nombre")).ToArray();
                MostrarBanner("verde", "¡Objetivo encontrado!  " + string.Join(" · ", obj),
                    "La ventana de elección está abierta en el juego con el alt " + J.S(est, "alt") + ". Elige tú la pieza; el bot no toca nada.",
                    "Entendido", () => { OcultarBanner(); bannerOcultoFin = fin; });
                if (fin != ultimoFinVisto) { ultimoFinVisto = fin; Avisar("¡Objetivo encontrado!", string.Join(", ", obj)); }
                if (bannerOcultoFin == fin) OcultarBanner();
                return;
            }
            if (anomalias.Count > anomaliasVistas)
            {
                var a = anomalias[anomalias.Count - 1];
                var it = J.G(a, "item");
                var posibles = "";
                var pz = BuscarPieza(J.S(it, "id"));
                if (pz != null) posibles = string.Join(", ", pz.Bonus.Select(b => Txt.De(Txt.Bonus, b)));
                var texto = J.S(a, "motivo").StartsWith("bonus")
                    ? J.S(it, "nombre") + " ha salido con " + Txt.De(Txt.Bonus, J.S(it, "bonus")) + " (alt " + J.S(a, "alt") + ", " + J.S(a, "ts") +
                      "). " + (posibles == "" ? "Según los archivos del juego esa pieza no debería tener bonus de infusión."
                                               : "Según los archivos del juego esa pieza solo puede tener: " + posibles + ".") + " El servidor no sigue la regla: avísame."
                    : J.S(it, "nombre") + " (" + J.S(it, "id") + "): " + J.S(a, "motivo") + ". Alt " + J.S(a, "alt") + ", " + J.S(a, "ts") + ".";
                int n = anomalias.Count - anomaliasVistas;
                MostrarBanner("violeta", "Algo no cuadra con las reglas" + (n > 1 ? "  (" + n + " casos)" : ""), texto, "Visto",
                    () => { anomaliasVistas = anomalias.Count; try { File.WriteAllText(Path.Combine(dirBot, "anomalias_vistas.txt"), anomaliasVistas.ToString()); } catch { } OcultarBanner(); });
                if (anomalias.Count > anomaliasAvisadas) { anomaliasAvisadas = anomalias.Count; Avisar("Algo no cuadra con las reglas", texto); }
                return;
            }
            if (!corriendo && salida == 1)
            {
                MostrarBanner("rojo", "El bot se ha detenido por un error", J.S(est, "error"), "Ver registro",
                    () => { tabs[2].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); tabs[2].IsChecked = true; bannerOcultoFin = fin; OcultarBanner(); });
                if (fin != ultimoFinVisto && fin > 0) { ultimoFinVisto = fin; Avisar("Mafiia Farever Helper: error", J.S(est, "error")); }
                if (bannerOcultoFin == fin) OcultarBanner();
                return;
            }
            if (requisitos != null)
            {
                var rq = requisitos;
                MostrarBanner(rq.Item1.StartsWith("Faltan huecos") || rq.Item1.StartsWith("Hay que actualizar") || rq.Item1.StartsWith("Queda un mod") ? "ambar" : "rojo", rq.Item1, rq.Item2, rq.Item3, () => { rq.Item4(); requisitos = Requisitos(); Refrescar(); });
                return;
            }
            if (bannerClave != "info") OcultarBanner();
        }
        double bannerOcultoFin = -2;
        List<object> anomalias = new List<object>(); int anomaliasVistas = -1, anomaliasAvisadas; long tamAnomalias = -1;

        void CargarAnomalias()
        {
            var r = Path.Combine(dirBot, "anomalias.jsonl");
            long t = File.Exists(r) ? new FileInfo(r).Length : 0;
            if (t == tamAnomalias) return;
            tamAnomalias = t;
            anomalias = new List<object>();
            if (t > 0) { CargarJsonl(r, anomalias); }
            if (anomaliasVistas < 0)
            {
                int v = 0;
                try { int.TryParse(File.ReadAllText(Path.Combine(dirBot, "anomalias_vistas.txt")).Trim(), out v); } catch { }
                anomaliasVistas = Math.Min(v, anomalias.Count);
                anomaliasAvisadas = anomaliasVistas;
            }
        }

        void MostrarBanner(string tipo, string tit, string txt, string boton, Action accion)
        {
            Brush c = tipo == "verde" ? VERDE : tipo == "ambar" ? AMBAR : tipo == "rojo" ? ROJO : tipo == "violeta" ? Br("#B79CFF") : CIAN;
            banner.Background = Tinte(c, 34); banner.BorderBrush = Tinte(c, 120);
            bannerTit.Text = tit; bannerTit.Foreground = c; bannerTxt.Text = txt;
            var clave = tipo + tit + txt;
            if (bannerClave != clave)
            {
                bannerClave = clave;
                bannerBtn.Visibility = boton == null ? Visibility.Collapsed : Visibility.Visible;
                bannerBtn.Content = boton;
                bannerAccion = accion;
                bannerBtn.Click -= ClickBanner; bannerBtn.Click += ClickBanner;
            }
            banner.Visibility = Visibility.Visible;
        }
        Action bannerAccion;
        void ClickBanner(object s, RoutedEventArgs e) { if (bannerAccion != null) bannerAccion(); }
        void OcultarBanner() { banner.Visibility = Visibility.Collapsed; bannerClave = ""; }

        System.Windows.Forms.NotifyIcon bandeja;
        void Avisar(string tit, string txt)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--captura") > 0) return;
            Parpadear();
            try
            {
                if (bandeja == null)
                {
                    bandeja = new System.Windows.Forms.NotifyIcon();
                    try { bandeja.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); }
                    catch { bandeja.Icon = System.Drawing.SystemIcons.Information; }
                    bandeja.Text = "Mafiia Farever Helper";
                    bandeja.BalloonTipClicked += (s, e) => { Activate(); };
                }
                bandeja.Visible = true;
                bandeja.ShowBalloonTip(8000, tit, txt == "" ? " " : txt, System.Windows.Forms.ToolTipIcon.Info);
            }
            catch { }
        }

        // ------------------------------------------------ carpeta del juego
        static bool EsJuego(string d)
        {
            try { return !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "Farever.exe")); } catch { return false; }
        }
        string JUEGO_JSON { get { return Path.Combine(dirBot, "juego.json"); } }

        /** Carpeta del juego: la elegida a mano (bot/juego.json) o la que encuentra en Steam. */
        string ResolverJuego()
        {
            var manual = J.S(J.Leer(JUEGO_JSON), "juego");
            if (EsJuego(manual)) return manual;
            return DetectarJuego() ?? JUEGO_DEFECTO;
        }

        /** Busca Farever (app 3672400) en todas las bibliotecas de Steam. */
        static string DetectarJuego()
        {
            var steams = new List<string>();
            Action<Microsoft.Win32.RegistryKey, string, string> reg = (raiz, clave, valor) =>
            {
                try { using (var k = raiz.OpenSubKey(clave)) { var v = k == null ? null : k.GetValue(valor) as string; if (!string.IsNullOrEmpty(v)) steams.Add(Path.GetFullPath(v)); } }
                catch { }
            };
            reg(Microsoft.Win32.Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            reg(Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
            reg(Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
            steams.Add(@"C:\Program Files (x86)\Steam");
            var libs = new List<string>();
            foreach (var s in steams)
            {
                libs.Add(s);
                try
                {
                    var vdf = File.ReadAllText(Path.Combine(s, @"steamapps\libraryfolders.vdf"));
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(vdf, "\"path\"\\s+\"([^\"]+)\""))
                        libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
                }
                catch { }
            }
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var nombre = "Farever";
                try
                {
                    var acf = File.ReadAllText(Path.Combine(lib, @"steamapps\appmanifest_3672400.acf"));
                    var m = System.Text.RegularExpressions.Regex.Match(acf, "\"installdir\"\\s+\"([^\"]+)\"");
                    if (m.Success) nombre = m.Groups[1].Value;
                }
                catch { }
                var c = Path.Combine(lib, "steamapps", "common", nombre);
                if (EsJuego(c)) return RutaReal(c);
            }
            return null;
        }

        /** La ruta con las mayusculas reales del disco (Steam guarda la suya en minusculas). */
        static string RutaReal(string ruta)
        {
            try
            {
                var di = new DirectoryInfo(ruta);
                if (di.Parent == null) return di.FullName.ToUpperInvariant();
                var hijo = di.Parent.GetDirectories(di.Name);
                return Path.Combine(RutaReal(di.Parent.FullName), hijo.Length > 0 ? hijo[0].Name : di.Name);
            }
            catch { return ruta; }
        }

        /** Fija la carpeta del juego (null = volver a detectarla) y la guarda para el bot. */
        void CambiarJuego(string carpeta)
        {
            try
            {
                if (carpeta == null) { if (File.Exists(JUEGO_JSON)) File.Delete(JUEGO_JSON); }
                else J.Escribir(JUEGO_JSON, new Dictionary<string, object> { { "juego", carpeta } });
            }
            catch { }
            JUEGO = ResolverJuego();
            estadoMod = EstadoMod(); requisitos = Requisitos();
            PintarJuego(); Refrescar();
        }

        void ElegirCarpetaJuego()
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "Elige la carpeta de Farever (la que contiene Farever.exe)";
                dlg.ShowNewFolderButton = false;
                if (EsJuego(JUEGO)) dlg.SelectedPath = JUEGO;
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                var d = dlg.SelectedPath;
                if (!EsJuego(d) && EsJuego(Path.Combine(d, "Farever"))) d = Path.Combine(d, "Farever");
                if (!EsJuego(d)) { MessageBox.Show(this, "En esa carpeta no está Farever.exe.\n\n" + d, "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                CambiarJuego(d);
            }
        }

        // ------------------------------------------------ sonido al encontrar pieza (bot/sonido.json)
        // {"archivo": "sonido_exito.<ext>" (copia en bot/) o "", "nombre": nombre original, "volumen": 0-1}.
        // Lo lee bucle.py en el momento de sonar, asi que no hace falta reiniciar el bot.
        string SONIDO_JSON { get { return Path.Combine(dirBot, "sonido.json"); } }
        static readonly string[] EXT_AUDIO = { ".mp3", ".wav", ".wma", ".m4a", ".aac" };
        TextBlock txtSonido; Button btnSonidoDefecto; Slider sldVolumen; TextBlock txtVolumen;
        System.Windows.Media.MediaPlayer reproductor; System.Media.SoundPlayer pitido;

        string SonidoArchivo() { return J.S(J.Leer(SONIDO_JSON), "archivo"); }
        double SonidoVolumen() { return Math.Max(0, Math.Min(1, J.D(J.Leer(SONIDO_JSON), "volumen", 1.0))); }

        void GuardarSonido(string archivo, string nombre, double volumen)
        {
            try
            {
                J.Escribir(SONIDO_JSON, new Dictionary<string, object> {
                    { "archivo", archivo ?? "" }, { "nombre", nombre ?? "" }, { "volumen", Math.Round(volumen, 2) } });
            }
            catch { }
        }

        FrameworkElement PanelSonido()
        {
            var panel = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            panel.Children.Add(Etiqueta("Sonido al encontrar pieza"));
            var fila = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var bots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var probar = new Button { Content = "▶ Probar", Style = Est("Boton"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Escucha el sonido con el volumen elegido" };
            probar.Click += (s, e) => ProbarSonido();
            btnSonidoDefecto = new Button { Content = "Por defecto", Style = Est("Boton"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Vuelve al pitido de siempre" };
            btnSonidoDefecto.Click += (s, e) => { PararSonido(); BorrarCopiasSonido(null); GuardarSonido("", "", sldVolumen.Value / 100); PintarSonido(); };
            var elegir = new Button { Content = "Cambiar…", Style = Est("Boton"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Elige un archivo de audio (mp3, wav, wma, m4a)" };
            elegir.Click += (s, e) => ElegirSonido();
            bots.Children.Add(probar); bots.Children.Add(btnSonidoDefecto); bots.Children.Add(elegir);
            // nombre del archivo en su propia linea (los nombres largos no caben junto a los botones)
            txtSonido = T("", 12, TEXTO, FontWeights.Normal); txtSonido.Margin = new Thickness(0, 0, 0, 8);
            txtSonido.TextTrimming = TextTrimming.CharacterEllipsis;
            panel.Children.Add(txtSonido);
            bots.HorizontalAlignment = HorizontalAlignment.Right;
            fila.Children.Add(bots);
            panel.Children.Add(fila);
            var filaVol = new DockPanel();
            var lblVol = T("Volumen", 12, APAGADO, FontWeights.Normal); lblVol.VerticalAlignment = VerticalAlignment.Center; lblVol.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(lblVol, Dock.Left); filaVol.Children.Add(lblVol);
            txtVolumen = T("", 12, TEXTO, FontWeights.SemiBold); txtVolumen.Width = 42; txtVolumen.TextAlignment = TextAlignment.Right; txtVolumen.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(txtVolumen, Dock.Right); filaVol.Children.Add(txtVolumen);
            sldVolumen = new Slider { Style = Est("Volumen"), Minimum = 0, Maximum = 100, SmallChange = 5, LargeChange = 10, IsSnapToTickEnabled = true, TickFrequency = 5, IsMoveToPointEnabled = true,
                Value = Math.Round(SonidoVolumen() * 100), VerticalAlignment = VerticalAlignment.Center };
            sldVolumen.ValueChanged += (s, e) =>
            {
                txtVolumen.Text = (int)sldVolumen.Value + " %";
                if (reproductor != null) reproductor.Volume = sldVolumen.Value / 100;
            };
            // se guarda al soltar (no en cada paso del arrastre)
            sldVolumen.PreviewMouseLeftButtonUp += (s, e) => GuardarVolumen();
            sldVolumen.KeyUp += (s, e) => GuardarVolumen();
            filaVol.Children.Add(sldVolumen);
            panel.Children.Add(filaVol);
            PintarSonido();
            return panel;
        }

        void GuardarVolumen()
        {
            var o = J.Leer(SONIDO_JSON);
            GuardarSonido(J.S(o, "archivo"), J.S(o, "nombre"), sldVolumen.Value / 100);
        }

        void PintarSonido()
        {
            if (txtSonido == null) return;
            var o = J.Leer(SONIDO_JSON);
            var archivo = J.S(o, "archivo");
            bool propio = archivo != "" && File.Exists(Path.Combine(dirBot, archivo));
            txtSonido.Text = propio ? "♪ " + (J.S(o, "nombre") != "" ? J.S(o, "nombre") : archivo) : "Pitido por defecto";
            txtSonido.ToolTip = txtSonido.Text;
            txtSonido.Foreground = propio ? TEXTO : APAGADO;
            btnSonidoDefecto.Visibility = propio ? Visibility.Visible : Visibility.Collapsed;
            txtVolumen.Text = (int)sldVolumen.Value + " %";
        }

        /** Borra las copias anteriores (bot/sonido_exito.*), menos la indicada. */
        void BorrarCopiasSonido(string salvo)
        {
            try
            {
                foreach (var f in Directory.GetFiles(dirBot, "sonido_exito.*"))
                    if (salvo == null || !string.Equals(Path.GetFileName(f), salvo, StringComparison.OrdinalIgnoreCase)) File.Delete(f);
            }
            catch { }
        }

        void ElegirSonido()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Elige el sonido para cuando encuentre una pieza",
                Filter = "Audio (*.mp3;*.wav;*.wma;*.m4a;*.aac)|*.mp3;*.wav;*.wma;*.m4a;*.aac",
                CheckFileExists = true
            };
            if (dlg.ShowDialog(this) != true) return;
            var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            if (Array.IndexOf(EXT_AUDIO, ext) < 0)
            {
                MessageBox.Show(this, "Ese tipo de archivo no se puede usar. Elige un mp3, wav, wma, m4a o aac.", "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            PararSonido();
            // copia dentro de bot/ para que siga sonando aunque el original se mueva o se borre
            var copia = "sonido_exito" + ext;
            try
            {
                BorrarCopiasSonido(null);
                File.Copy(dlg.FileName, Path.Combine(dirBot, copia), true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "No he podido copiar el archivo:\n\n" + ex.Message, "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            GuardarSonido(copia, Path.GetFileName(dlg.FileName), sldVolumen.Value / 100);
            PintarSonido();
            ProbarSonido();
        }

        void PararSonido()
        {
            try { if (reproductor != null) { reproductor.Stop(); reproductor.Close(); reproductor = null; } } catch { }
            try { if (pitido != null) { pitido.Stop(); pitido.Dispose(); pitido = null; } } catch { }
        }

        void ProbarSonido()
        {
            PararSonido();
            double vol = sldVolumen.Value / 100;
            var archivo = SonidoArchivo();
            var ruta = archivo == "" ? "" : Path.Combine(dirBot, archivo);
            if (ruta != "" && File.Exists(ruta))
            {
                reproductor = new System.Windows.Media.MediaPlayer();
                reproductor.MediaFailed += (s, e) => MessageBox.Show(this, "No se puede reproducir ese archivo. Prueba con otro (mp3 o wav).", "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Warning);
                reproductor.Open(new Uri(ruta));
                reproductor.Volume = vol;
                reproductor.Play();
                return;
            }
            if (vol <= 0) return;
            pitido = new System.Media.SoundPlayer(new MemoryStream(PitidosWav(vol)));
            pitido.Play();
        }

        /** Igual que pitidos_wav() de bucle.py: 5 pitidos de 1200 Hz (300 ms, 150 ms de pausa). */
        static byte[] PitidosWav(double volumen)
        {
            const int hz = 1200, tasa = 44100;
            double amp = 32767 * 0.6 * Math.Max(0, Math.Min(1, volumen));
            var datos = new MemoryStream();
            var w = new BinaryWriter(datos);
            int n = (int)(tasa * 0.3), pausa = (int)(tasa * 0.15);
            for (int i = 0; i < 5; i++)
            {
                for (int k = 0; k < n; k++)
                {
                    double env = Math.Min(1.0, Math.Min(k / 220.0, (n - k) / 220.0));
                    w.Write((short)(amp * env * Math.Sin(2 * Math.PI * hz * k / tasa)));
                }
                if (i < 4) for (int k = 0; k < pausa; k++) w.Write((short)0);
            }
            w.Flush();
            var pcm = datos.ToArray();
            var wav = new MemoryStream();
            var o = new BinaryWriter(wav);
            o.Write(Encoding.ASCII.GetBytes("RIFF")); o.Write(36 + pcm.Length); o.Write(Encoding.ASCII.GetBytes("WAVE"));
            o.Write(Encoding.ASCII.GetBytes("fmt ")); o.Write(16); o.Write((short)1); o.Write((short)1);
            o.Write(tasa); o.Write(tasa * 2); o.Write((short)2); o.Write((short)16);
            o.Write(Encoding.ASCII.GetBytes("data")); o.Write(pcm.Length); o.Write(pcm);
            o.Flush();
            return wav.ToArray();
        }

        TextBlock txtCarpeta, txtCarpetaEstado; Button btnCarpeta, btnDetectar;
        void PintarJuego()
        {
            if (txtCarpeta == null) return;
            bool ok = EsJuego(JUEGO), manual = EsJuego(J.S(J.Leer(JUEGO_JSON), "juego"));
            txtCarpeta.Text = JUEGO;
            txtCarpetaEstado.Text = !ok ? "✗ No encuentro Farever.exe aquí: elige la carpeta del juego"
                : manual ? "✓ Elegida a mano" : "✓ Detectada automáticamente en Steam";
            txtCarpetaEstado.Foreground = ok ? VERDE : ROJO;
            btnCarpeta.IsEnabled = btnDetectar.IsEnabled = !corriendo;
            btnDetectar.Visibility = manual ? Visibility.Visible : Visibility.Collapsed;
        }

        // ------------------------------------------------ requisitos
        /** python.exe: PATH (sin el atajo de la Store), registro (PythonCore) o la carpeta tipica. null si no hay. */
        static string Python()
        {
            foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    var p = Path.Combine(d.Trim(), "python.exe");
                    if (d.Trim() != "" && File.Exists(p) && !p.Contains("WindowsApps")) return p;
                }
                catch { }
            }
            var candidatos = new List<string>();
            foreach (var raiz in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
                foreach (var vista in new[] { @"SOFTWARE\Python\PythonCore", @"SOFTWARE\WOW6432Node\Python\PythonCore" })
                    try
                    {
                        using (var k = raiz.OpenSubKey(vista))
                            if (k != null)
                                foreach (var ver in k.GetSubKeyNames())
                                    using (var ip = k.OpenSubKey(ver + @"\InstallPath"))
                                    {
                                        var exe = ip == null ? null : ip.GetValue("ExecutablePath") as string;
                                        if (string.IsNullOrEmpty(exe) && ip != null) { var dir = ip.GetValue("") as string; if (!string.IsNullOrEmpty(dir)) exe = Path.Combine(dir, "python.exe"); }
                                        if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) candidatos.Add(exe);
                                    }
                    }
                    catch { }
            try
            {
                var progs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Python");
                if (Directory.Exists(progs))
                    foreach (var d in Directory.GetDirectories(progs, "Python3*")) { var exe = Path.Combine(d, "python.exe"); if (File.Exists(exe)) candidatos.Add(exe); }
            }
            catch { }
            // la version mas alta (Python313 > Python39)
            return candidatos.OrderByDescending(c => VersionDe(c)).FirstOrDefault();
        }
        static int VersionDe(string exe)
        {
            var m = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(Path.GetDirectoryName(exe)) ?? "", @"(\d)(\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) * 100 + int.Parse(m.Groups[2].Value) : 0;
        }

        /** Lo que falta para que el bot pueda funcionar; null si esta todo. {titulo, texto, boton, accion} */
        Tuple<string, string, string, Action> requisitos;
        Tuple<string, string, string, Action> Requisitos()
        {
            if (!EsJuego(JUEGO))
                return Tuple.Create("No encuentro Farever",
                    "No he encontrado el juego en tus bibliotecas de Steam. Elige la carpeta donde está Farever.exe.",
                    "Elegir carpeta", (Action)ElegirCarpetaJuego);
            if (!File.Exists(Path.Combine(JUEGO, @"hlx\loader\hlx-loader.hl")))
                return Tuple.Create("Falta HLX Core (el cargador de mods)",
                    "Instala HLX Core en Farever (por ejemplo con Vortex, desde Nexus Mods) y después pulsa «Instalar mod» aquí con el juego cerrado.",
                    "Comprobar de nuevo", (Action)(() => { requisitos = Requisitos(); }));
            if (estadoMod == "falta")
                return Tuple.Create("Falta instalar el mod (Mod Utils)",
                    "Es el mod que permite a la app manejar el juego. Cierra el juego y pulsa «Instalar mod».",
                    "Instalar mod", (Action)InstalarMod);
            if (estadoMod == "viejo")
                return Tuple.Create("Hay que actualizar el mod",
                    "Esta versión de la app trae Mod Utils " + VersionMod() + " y en el juego hay otra versión. Cierra el juego y pulsa «Actualizar mod»: instala la nueva y quita lo que sobre de versiones anteriores.",
                    "Actualizar mod", (Action)InstalarMod);
            if (estadoMod == "restos")
                return Tuple.Create("Queda un mod antiguo instalado",
                    "En el juego sigue " + string.Join(", ", ModsAntiguos()) + " (el nombre anterior de Mod Utils) y chocaría con el nuevo. Cierra el juego y pulsa «Quitar mod antiguo».",
                    "Quitar mod antiguo", (Action)InstalarMod);
            if (Python() == null)
                return Tuple.Create("Falta Python",
                    "El bot necesita Python 3 (gratis). Al instalarlo marca «Add python.exe to PATH» y vuelve a abrir la app.",
                    "Descargar Python", (Action)(() => { try { Process.Start("https://www.python.org/downloads/"); } catch { } }));
            int propios = PersonajesPropios();
            if (propios > 6)
                return Tuple.Create("Faltan huecos de personaje",
                    "Tienes " + propios + " personajes que no son alts y la cuenta admite 8. El bot necesita 2 huecos libres para crear y rotar los alts: deja como mucho 6 personajes propios.",
                    "Comprobar de nuevo", (Action)(() => { requisitos = Requisitos(); }));
            return null;
        }

        /** Personajes que no son alts, segun la ultima lista que vio el mod (-1 si no se sabe). */
        static int PersonajesPropios()
        {
            try
            {
                var ev = Path.Combine(MOD_CFG, "eventos.jsonl");
                if (!File.Exists(ev)) return -1;
                using (var fs = new FileStream(ev, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(Math.Max(0, fs.Length - 512 * 1024), SeekOrigin.Begin);
                    var lineas = new StreamReader(fs, Encoding.UTF8).ReadToEnd().Split('\n');
                    for (int i = lineas.Length - 1; i >= 0; i--)
                    {
                        if (lineas[i].IndexOf("\"personajes\"", StringComparison.Ordinal) < 0) continue;
                        var o = J.Parse(lineas[i]);
                        if (J.S(o, "tipo") != "personajes") continue;
                        var alts = new[] { "111", "222", "333", "444" };
                        return J.A(J.G(o, "datos"), "lista").Count(p => !(alts.Contains(J.S(p, "nombre")) && J.D(p, "nivel", 99) <= 5));
                    }
                }
            }
            catch { }
            return -1;
        }

        // ------------------------------------------------ escala (pantallas pequeñas / escalado alto)
        const double DISENO_W = 1200, DISENO_H = 790;   // por debajo de esto la interfaz se reduce entera
        Border marco; double escala = 1;
        void AjustarEscala()
        {
            var raizUi = marco.Child as FrameworkElement;
            if (raizUi == null || marco.ActualWidth <= 0) return;
            double s = Math.Min(1, Math.Min(marco.ActualWidth / DISENO_W, marco.ActualHeight / DISENO_H));
            s = Math.Max(0.5, Math.Round(s, 3));
            if (Math.Abs(s - escala) < 0.004) return;
            escala = s;
            raizUi.LayoutTransform = s >= 1 ? Transform.Identity : new ScaleTransform(s, s);
            // con escala el modo "Display" deja el texto borroso: se usa el ideal
            TextOptions.SetTextFormattingMode(this, s >= 1 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
        }

        // ------------------------------------------------ acciones

        void Iniciar()
        {
            if (Elegidas.Count == 0) { MessageBox.Show(this, "Marca al menos una pieza objetivo.", "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            estadoMod = EstadoMod(); requisitos = Requisitos();
            if (requisitos != null) { Refrescar(); MessageBox.Show(this, requisitos.Item1 + "\n\n" + requisitos.Item2, "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            if (!juegoAbierto) { MessageBox.Show(this, "Abre el juego y quédate en la selección de personaje (o en el mundo con un alt).", "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Information); return; }

            Guardar();
            try { File.Delete(Path.Combine(dirBot, "PARAR")); } catch { }
            var log = Path.Combine(dirBot, "bucle.log");
            try { File.AppendAllText(log, "\r\n===== Sesión iniciada desde la app " + DateTime.Now.ToString("dd/MM HH:mm") + " =====\r\n", new UTF8Encoding(false)); } catch { }
            var args = "-u -I \"" + Path.Combine(dirBot, "bucle.py") + "\" " + ArgsAjustes();
            try { File.WriteAllText(ARGS_LANZADOS, ArgsAjustes(), new UTF8Encoding(false)); } catch { }
            var psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + Python() + "\" " + args + " >> \"" + log + "\" 2>&1\"")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dirBot };
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            try { Process.Start(psi); lanzado = DateTime.Now; bannerOcultoFin = -2; OcultarBanner(); }
            catch (Exception e) { MessageBox.Show(this, "No he podido lanzar el bot:\n" + e.Message, "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        bool AlijoOClaseDistintosAlArranque()
        {
            // con el mod viejo, el alijo/clase efectivos son los que tenia config.json al arrancar el juego
            try
            {
                var juego = Process.GetProcessesByName("Farever").FirstOrDefault();
                var rc = Path.Combine(MOD_CFG, "config.json");
                return juego != null && File.GetLastWriteTime(rc) > juego.StartTime;
            }
            catch { return false; }
        }

        void PararTrasIntento()
        {
            try { File.WriteAllText(Path.Combine(dirBot, "PARAR"), "app"); } catch { }
        }

        void PararYa()
        {
            var r = MessageBox.Show(this, "Parar ya corta el intento en curso. Si el cache está fuera del stash se quedará en el inventario del alt y tendrás que devolverlo a mano.\n\nLo normal es usar \"Parar tras este intento\". ¿Parar ya de todos modos?",
                "Mafiia Farever Helper", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            bool fuera = J.B(est, "alijoFuera");
            try { Process.GetProcessById((int)J.D(est, "pid", 0)).Kill(); } catch { }
            try
            {
                var d = J.Leer(Path.Combine(dirBot, "estado_bot.json")) as Dictionary<string, object>;
                if (d != null) { d["activo"] = false; d["fase"] = "Parado a mano"; d["fin"] = Ahora(); d["salida"] = 0; J.Escribir(Path.Combine(dirBot, "estado_bot.json"), d); }
            }
            catch { }
            // que el heroe deje de caminar si estaba en ruta
            EnviarComando("parar_ruta");
            if (fuera)
                try { File.WriteAllText(Path.Combine(dirBot, "ALIJO_FUERA"), "{\"motivo\":\"parado a mano\"}"); } catch { }
        }

        static long EnviarComando(string accion)
        {
            long id = (long)(Ahora() * 1000) % 2000000000;
            try
            {
                var c = Path.Combine(MOD_CFG, "comando.json");
                File.WriteAllText(c + ".tmp", "{\"id\":" + id + ",\"accion\":\"" + accion + "\"}", new UTF8Encoding(false));
                if (File.Exists(c)) File.Replace(c + ".tmp", c, null); else File.Move(c + ".tmp", c);
            }
            catch { }
            return id;
        }

        bool probando;
        void ProbarConexion()
        {
            probando = true; txtConexion.Text = "probando…"; txtConexion.Foreground = APAGADO;
            var ev = Path.Combine(MOD_CFG, "eventos.jsonl");
            long pos = File.Exists(ev) ? new FileInfo(ev).Length : 0;
            long id = EnviarComando("ping");
            new Thread(() =>
            {
                string res = null;
                var fin = DateTime.Now.AddSeconds(5);
                while (DateTime.Now < fin && res == null)
                {
                    Thread.Sleep(150);
                    try
                    {
                        using (var fs = new FileStream(ev, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            fs.Seek(pos, SeekOrigin.Begin);
                            var sr = new StreamReader(fs, Encoding.UTF8); string l;
                            while ((l = sr.ReadLine()) != null)
                            {
                                var o = J.Parse(l);
                                if (J.S(o, "tipo") == "resultado" && (long)J.D(J.G(o, "datos"), "id", -1) == id) res = J.S(J.G(o, "datos"), "detalle");
                            }
                        }
                    }
                    catch { }
                }
                Dispatcher.Invoke(new Action(() =>
                {
                    probando = false;
                    if (res == null) { txtConexion.Text = "El mod no responde"; txtConexion.Foreground = ROJO; }
                    else
                    {
                        var esc = res == "seleccion_personaje" ? "selección de personaje" : res == "mundo" ? "en el mundo" : res;
                        txtConexion.Text = "Conectado · " + esc; txtConexion.Foreground = VERDE;
                    }
                }));
            }) { IsBackground = true }.Start();
        }

        void InstalarMod()
        {
            if (Process.GetProcessesByName("Farever").Length > 0) { MessageBox.Show(this, "Cierra el juego antes de instalar o actualizar el mod (el juego lo tiene cargado).", "Mafiia Farever Helper"); return; }
            if (corriendo) { MessageBox.Show(this, "Para el bot antes de tocar el mod.", "Mafiia Farever Helper"); return; }
            var antes = estadoMod;
            try
            {
                var nuestro = Path.Combine(raiz, @"mod\pkg\hlx\mods\mod-utils\mod-utils.hl");
                Directory.CreateDirectory(Path.GetDirectoryName(MOD_HL));
                File.Copy(nuestro, MOD_HL, true);
                // nombres anteriores del mod: se quitan (los dos a la vez chocarian)
                foreach (var n in MODS_ANTIGUOS)
                    foreach (var viejo in new[] { @"hlx\mods\" + n, @"hlx\config\" + n })
                        try { var d = Path.Combine(JUEGO, viejo); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
                var readme = Path.Combine(Path.GetDirectoryName(nuestro), "README.txt");
                if (File.Exists(readme)) File.Copy(readme, Path.Combine(Path.GetDirectoryName(MOD_HL), "README.txt"), true);
                // la ruta hasta el Guild Merchant la lee el mod de su carpeta de config
                var ruta = Path.Combine(dirBot, "ruta.json");
                if (File.Exists(ruta)) { Directory.CreateDirectory(MOD_CFG); File.Copy(ruta, Path.Combine(MOD_CFG, "ruta.json"), true); }
                estadoMod = EstadoMod();
                requisitos = Requisitos(); Refrescar();
                var hecho = antes == "viejo" ? "Mod Utils actualizado a la versión " + VersionMod() + "." : antes == "restos" ? "Mod antiguo quitado." : "Mod Utils " + VersionMod() + " instalado.";
                MessageBox.Show(this, estadoMod == "ok" ? hecho + " Ya puedes abrir el juego."
                    : estadoMod == "restos" ? "No he podido borrar el mod antiguo (" + string.Join(", ", ModsAntiguos()) + "). Bórralo a mano en la carpeta hlx\\mods del juego."
                    : "La copia no coincide; revisa permisos de la carpeta del juego.", "Mafiia Farever Helper");
            }
            catch (Exception e) { MessageBox.Show(this, "No he podido instalar el mod:\n" + e.Message, "Mafiia Farever Helper", MessageBoxButton.OK, MessageBoxImage.Error); }
        }
    }

    class ConvSiNo : System.Windows.Data.IValueConverter
    {
        readonly object si, no;
        public ConvSiNo(object si, object no) { this.si = si; this.no = no; }
        public object Convert(object v, Type t, object p, CultureInfo c) { return v is bool && (bool)v ? si : no; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }

    static class Estilos
    {
        public const string XAML = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Boton' TargetType='Button'>
    <Setter Property='Foreground' Value='#E8EAF0'/>
    <Setter Property='Background' Value='#222733'/>
    <Setter Property='BorderBrush' Value='#323947'/>
    <Setter Property='Padding' Value='16,9'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='9' Padding='{TemplateBinding Padding}'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4A5263'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.35'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='BotonAcento' TargetType='Button' BasedOn='{StaticResource Boton}'>
    <Setter Property='Background'><Setter.Value>
      <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#8B6CFF' Offset='0'/><GradientStop Color='#5B3FE0' Offset='1'/></LinearGradientBrush>
    </Setter.Value></Setter>
    <Setter Property='BorderBrush' Value='#9C82FF'/>
    <Setter Property='Foreground' Value='White'/>
  </Style>
  <Style x:Key='BotonPeligro' TargetType='Button' BasedOn='{StaticResource Boton}'>
    <Setter Property='Background' Value='#2A1A1F'/>
    <Setter Property='BorderBrush' Value='#5A2A33'/>
    <Setter Property='Foreground' Value='#FF8A96'/>
  </Style>
  <Style x:Key='Enlace' TargetType='Button'>
    <Setter Property='Foreground' Value='#A28CFF'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='Transparent' Padding='4,3'><ContentPresenter VerticalAlignment='Center'/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#C9BCFF'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='0.35'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Carta' TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='#E8EAF0'/>
    <Setter Property='Background' Value='#1A1E27'/>
    <Setter Property='BorderBrush' Value='#2A303C'/>
    <Setter Property='Padding' Value='14,11'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToggleButton'>
        <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1.5' CornerRadius='11' Padding='{TemplateBinding Padding}'>
          <ContentPresenter HorizontalAlignment='Stretch'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#3E4656'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='b' Property='BorderBrush' Value='#7C5CFF'/>
            <Setter TargetName='b' Property='Background' Value='#1E1B33'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Segmento' TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='#B8C0D0'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToggleButton'>
        <Border x:Name='b' Background='#1A1E27' BorderBrush='#2A303C' BorderThickness='1.5' CornerRadius='9' Padding='6,9'>
          <ContentPresenter HorizontalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#3E4656'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='b' Property='Background' Value='#7C5CFF'/>
            <Setter TargetName='b' Property='BorderBrush' Value='#7C5CFF'/>
            <Setter Property='Foreground' Value='White'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Pestana' TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='#8A93A6'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Margin' Value='0,0,6,0'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToggleButton'>
        <Border x:Name='b' Background='Transparent' CornerRadius='8' Padding='14,7'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#E8EAF0'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='b' Property='Background' Value='#222733'/>
            <Setter Property='Foreground' Value='#E8EAF0'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Chip' TargetType='ToggleButton'>
    <Setter Property='Foreground' Value='#9AA3B5'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToggleButton'>
        <Border x:Name='b' Background='#20252F' BorderBrush='#333A48' BorderThickness='1' CornerRadius='13' Padding='11,4,11,5'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4A5263'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='b' Property='Background' Value='#3A2E80'/>
            <Setter TargetName='b' Property='BorderBrush' Value='#8B6CFF'/>
            <Setter Property='Foreground' Value='White'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='ChipPrisma' TargetType='ToggleButton' BasedOn='{StaticResource Chip}'>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToggleButton'>
        <Border x:Name='b' Background='#20252F' BorderBrush='#333A48' BorderThickness='1' CornerRadius='13' Padding='11,4,11,5'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4A5263'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='b' Property='Background'>
              <Setter.Value><LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                <GradientStop Color='#FF6B9D' Offset='0'/><GradientStop Color='#FFD23F' Offset='0.35'/>
                <GradientStop Color='#3DDC97' Offset='0.7'/><GradientStop Color='#5DA9FF' Offset='1'/>
              </LinearGradientBrush></Setter.Value>
            </Setter>
            <Setter TargetName='b' Property='BorderBrush' Value='Transparent'/>
            <Setter Property='Foreground' Value='#161022'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='ChipPrismaMini' TargetType='ToggleButton' BasedOn='{StaticResource Chip}'>
    <Setter Property='FontSize' Value='10'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ToggleButton'>
        <Border x:Name='b' Background='#20252F' BorderBrush='#333A48' BorderThickness='1' CornerRadius='7' Padding='0,2,0,3'>
          <ContentPresenter HorizontalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#4A5263'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='b' Property='Background'>
              <Setter.Value><LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                <GradientStop Color='#FF6B9D' Offset='0'/><GradientStop Color='#FFD23F' Offset='0.35'/>
                <GradientStop Color='#3DDC97' Offset='0.7'/><GradientStop Color='#5DA9FF' Offset='1'/>
              </LinearGradientBrush></Setter.Value>
            </Setter>
            <Setter TargetName='b' Property='BorderBrush' Value='Transparent'/>
            <Setter Property='Foreground' Value='#161022'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Entrada' TargetType='TextBox'>
    <Setter Property='Foreground' Value='#E8EAF0'/>
    <Setter Property='CaretBrush' Value='#E8EAF0'/>
    <Setter Property='SelectionBrush' Value='#7C5CFF'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='TextAlignment' Value='Center'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='TextBox'>
        <Border x:Name='b' Background='#0F1218' BorderBrush='#2F3644' BorderThickness='1.5' CornerRadius='8' Padding='6,6'>
          <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#7C5CFF'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Interruptor' TargetType='CheckBox'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='CheckBox'>
        <Border x:Name='pista' Width='42' Height='24' CornerRadius='12' Background='#2A303C'>
          <Ellipse x:Name='bola' Width='18' Height='18' Fill='#C8CEDA' HorizontalAlignment='Left' Margin='3,0'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='pista' Property='Background' Value='#7C5CFF'/>
            <Setter TargetName='bola' Property='HorizontalAlignment' Value='Right'/>
            <Setter TargetName='bola' Property='Fill' Value='White'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Volumen' TargetType='Slider'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Focusable' Value='True'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='Slider'>
        <Grid Height='22' Background='Transparent'>
          <Border Height='6' CornerRadius='3' Background='#2A303C' VerticalAlignment='Center'/>
          <Track x:Name='PART_Track'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>
                  <Border Height='6' CornerRadius='3,0,0,3' Background='#7C5CFF'/>
                </ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>
                  <Border Background='Transparent'/>
                </ControlTemplate></RepeatButton.Template>
              </RepeatButton>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
              <Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
                <Ellipse x:Name='bola' Width='16' Height='16' Fill='White'/>
                <ControlTemplate.Triggers>
                  <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bola' Property='Fill' Value='#D9D0FF'/></Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate></Thumb.Template></Thumb>
            </Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='8'/>
    <Setter Property='MinWidth' Value='8'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'><Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Track x:Name='PART_Track' IsDirectionReversed='True' Margin='0,4'>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Border Background='#343B4A' CornerRadius='4'/>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#222733'/>
    <Setter Property='Foreground' Value='#E8EAF0'/>
    <Setter Property='BorderBrush' Value='#3E4656'/>
  </Style>
</ResourceDictionary>";
    }
}
