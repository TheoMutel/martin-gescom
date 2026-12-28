using System;
using System.Windows.Forms;

namespace OxygeneUsbImport;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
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
            var csv = OxygeneTransfer.GetCsvPath(args[1]);
            OxygeneAutomation.Import(csv, args[2]);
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
