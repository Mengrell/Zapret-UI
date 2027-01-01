namespace Zapret;

internal static partial class Program
{
    static partial void SelectTestProfile(ref ZapretProfile project);
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--stop-strategy",var number,var key] && int.TryParse(number,out int pid))
        {
            try { StrategiesInSession.Stop(pid,key); }
            catch { Environment.ExitCode = 1; }
            return;
        }
        ApplicationConfiguration.Initialize();
        var project = new ZapretProfile(ZapretProfile.DataDir);
        SelectTestProfile(ref project);
        // Старый обновлятор запускает EXE без ShellExecute и ждёт сигнала готовности.
        // При перезапуске после обновления сохраняем права родительского процесса.
        if (project.IsDesktop && args.Length == 0)
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            if (!new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            {
                try
                {
                    using var elevated = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                    {
                        UseShellExecute = true, Verb = "runas", WorkingDirectory = AppContext.BaseDirectory
                    });
                }
                catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Zapret UI"); }
                return;
            }
        }
        string instance = project.IsDesktop ? "Zapret.UI" : "Zapret.UI.Preview";
        using var mutex = new Mutex(false, @"Local\" + instance);
        using var signal = AppRestart.OpenSignal(args);
        bool ownsMutex = false;
        bool Acquire(int wait)
        {
            try { ownsMutex = mutex.WaitOne(wait); }
            catch (AbandonedMutexException) { ownsMutex = true; }
            return ownsMutex;
        }
        void Ready()
        {
            // Сначала сообщаем о готовности окна. Только после этого прежний процесс освободит мьютекс.
            signal!.Set();
            if (!Acquire(15000)) throw new IOException("Не удалось завершить перезапуск Zapret UI.");
            AppRestart.SaveBackup(args[1],project.LocalDir);
        }
        using var restore=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local" + instance + ".Restore");
        if (signal == null && !Acquire(0)) { restore.Set(); return; }
        try
        {
            project.Prepare(AppContext.BaseDirectory);
            if (args is ["--prepare"]) return;
            using var window=new MainWindow(project, signal == null ? null : Ready);
            window.ListenForRestore(restore);
            Application.Run(window);
        }
        catch (Exception ex)
        {
            Environment.ExitCode = 1;
            if (signal == null) MessageBox.Show(ex.Message, "Zapret");
        }
        finally { if (ownsMutex) mutex.ReleaseMutex(); }
    }
}
