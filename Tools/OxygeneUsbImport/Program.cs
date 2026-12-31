using System;
using System.Windows.Forms;

namespace OxygeneUsbImport;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && string.Equals(args[0], "--convert-only", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                Console.WriteLine(OxygeneTransfer.GetFecPath(args[1]));
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
        }
        if (args.Length > 0 && string.Equals(args[0], "--once", StringComparison.OrdinalIgnoreCase))
        {
            return RunOnce(args);
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    private static int RunOnce(string[] args)
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("Usage : OxygeneUsbImport --once <dossier Compta_> <oxygovl.exe>");
            return 2;
        }

        try
        {
            var fec = OxygeneTransfer.GetFecPath(args[1]);
            OxygeneAutomation.Import(fec, args[2]);
            OxygeneTransfer.MarkProcessed(args[1]);
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }
}
