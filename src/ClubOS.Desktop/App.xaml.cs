using System.Globalization;
using System.Windows;

namespace ClubOS.Desktop;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var persianCulture = new CultureInfo("fa-IR");
        CultureInfo.DefaultThreadCurrentCulture = persianCulture;
        CultureInfo.DefaultThreadCurrentUICulture = persianCulture;

        base.OnStartup(e);
    }
}
