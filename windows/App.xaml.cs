using System.Windows;
using System.IO;

namespace NovaStudio;

public partial class App : Application
{
    private async void Launch(object sender, StartupEventArgs e)
    {
        try
        {
            var file = e.Args.FirstOrDefault();
            bool theme = string.Equals(Path.GetFileName(file), "theme.json", StringComparison.OrdinalIgnoreCase);
            var initial = file == null || theme ? Artwork.Sample() :
                PublicDesign.IsDesign(file) ? PublicDesign.Open(file) : ThemeProject.Open(file);
            Native.Validate(initial);
            var editor = new Editor(initial, theme ? null : file);
            if (theme) editor.OpenTheme(Path.GetDirectoryName(Path.GetFullPath(file!))!);
            editor.Show();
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
