#if !STORE_BUILD
using Velopack;
#endif

namespace Myosteady.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
#if !STORE_BUILD
        // Must be the first statement in Main for the Velopack installer/updater hooks.
        VelopackApp.Build().Run();
#endif
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
