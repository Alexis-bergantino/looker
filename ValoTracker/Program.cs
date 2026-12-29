namespace ValoTracker;

static class Program
{
    /// <summary>Version d'essai : nom, données et instance séparés, pas de mise à jour ni de démarrage avec Windows.</summary>
#if ESSAI
    public static readonly bool Essai = true;
    public const string AppName = "Looker essai";
#else
    public static readonly bool Essai = false;
    public const string AppName = "Looker";
#endif

    [STAThread]
    static void Main()
    {
        // Une seule instance à la fois.
        using var mutex = new Mutex(true, AppName + ".SingleInstance", out bool first);
        // Si Looker tourne déjà (par exemple caché au démarrage), on lui demande simplement de s'afficher.
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, AppName + ".Show");
        if (!first && !Environment.GetCommandLineArgs().Contains("--test")) { showSignal.Set(); return; }

        ApplicationConfiguration.Initialize();
        // Une erreur imprévue est notée dans log.txt au lieu d'arrêter Looker en pleine partie.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Store.Log("erreur : " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Store.Log("erreur fatale : " + e.ExceptionObject);
        var render = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--render-splash="));
        if (render != null)
        {
            // Outil de test : enregistre quelques images de l'animation.
            foreach (var t in new[] { 0.1, 0.3, 0.5, 0.7, 0.9, 1.1, 1.6, 2.4, 2.7, 2.9, 3.0, 3.3 })
            {
                using var s = new Splash { FixedT = t };
                using var bmp = new Bitmap(s.Width, s.Height);
                s.DrawToBitmap(bmp, new Rectangle(0, 0, s.Width, s.Height));
                bmp.Save(Path.Combine(render[16..], $"splash_{t:0.0}.png"));
            }
            return;
        }
        if (Environment.GetCommandLineArgs().Contains("--splash"))
        {
            // Test de l'animation seule (hors écran avec --test)
            using var s = new Splash();
            if (Environment.GetCommandLineArgs().Contains("--test")) { s.StartPosition = FormStartPosition.Manual; s.Location = new Point(-4000, -4000); s.ShowInTaskbar = true; }
            Application.Run(s);
            return;
        }
        var form = new MainForm();
        if (!Environment.GetCommandLineArgs().Contains("--test") && !MainForm.Background && form.SplashEnabled)
        {
            using var splash = new Splash();
            splash.ShowDialog();
        }
        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => form.ShowFromOtherInstance(), null, Timeout.Infinite, false);
        Application.Run(form);
    }
}
