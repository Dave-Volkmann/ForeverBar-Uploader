namespace ForeverBar.Uploader;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, @"Local\ForeverBarUploader", out var first);
        if (!first)
        {
            MessageBox.Show("ForeverBar Uploader läuft bereits im Infobereich.", "ForeverBar Uploader");
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        mutex.ReleaseMutex();
    }
}
