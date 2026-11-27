namespace DayZPulseLauncher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Штатная тёмная тема WinForms: скроллбары, поля ввода, чекбоксы и
        // списки становятся тёмными — иначе окно выглядит как обычный WinForms.
        Application.SetColorMode(SystemColorMode.Dark);
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
