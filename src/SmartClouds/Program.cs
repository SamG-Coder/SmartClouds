using SmartClouds.App;
using SmartClouds.Core;

namespace SmartClouds;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (!AppOptions.TryParse(args, out AppOptions options, out string? error))
        {
            if (error is not null)
            {
                Log.Error(error);
            }

            Console.WriteLine(AppOptions.Usage);
            return error is null ? 0 : 2;
        }

        try
        {
            using var app = new Application(options);
            app.Run();
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            return 1;
        }
    }
}
