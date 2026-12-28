using GestionMsDos.Data;
using GestionMsDos.Forms;

namespace GestionMsDos;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        try
        {
            Database.Initialize();
            ApplicationDisplay.FontSize = new ApplicationDisplaySettingsRepository().GetFontSize();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Impossible d'initialiser la base de données locale.\n{ex.Message}",
                "Démarrage impossible",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        Application.Run(new MainForm());
    }
}
