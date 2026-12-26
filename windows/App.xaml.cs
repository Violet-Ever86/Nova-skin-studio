using System.Windows;

namespace NovaStudio;

public partial class App : Application
{
    private void Launch(object sender, StartupEventArgs e)
    {
        try
        {
            var file = e.Args.FirstOrDefault();
            var initial = file == null ? Artwork.Sample() : ThemeProject.Open(file);
            Native.Validate(initial);
            new Editor(initial, file).Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "无法启动星语皮肤工坊", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
