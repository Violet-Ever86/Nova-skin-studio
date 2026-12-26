using System.Windows;

namespace NovaStudio;

public partial class App : Application
{
    private async void Launch(object sender, StartupEventArgs e)
    {
        try
        {
            var file = e.Args.FirstOrDefault();
            var initial = file == null ? Artwork.Sample() : ThemeProject.Open(file);
            Native.Validate(initial);
            new Editor(initial, file).Show();
            // Keep startup independent of GitHub availability and never send the open file.
            try { await Gallery.Store.Refresh(); }
            catch (Exception ex) when (GalleryStore.IsUnavailable(ex)) { }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "无法启动星语皮肤工坊", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
