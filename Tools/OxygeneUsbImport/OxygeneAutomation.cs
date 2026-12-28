using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using Forms = System.Windows.Forms;

namespace OxygeneUsbImport;

internal static class OxygeneAutomation
{
    private const string ProcessName = "oxygovl";
    private const string ImportViewName = "Importation de données";
    private const string ImportDialogFileFieldId = "4100";
    private const string ImportDialogFormatId = "4123";
    private const string ImportDialogHeaderModeId = "4126";
    private const string ImportDialogExecuteId = "4132";
    private const string ImportListButtonId = "4103";

    private const uint LeftButtonDown = 0x0002;
    private const uint LeftButtonUp = 0x0004;
    private const uint SetTextMessage = 0x000C;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(
        IntPtr window, uint message, IntPtr parameter, string text);

    public static string? TryFindRunningExecutable()
    {
        var process = FindRunningProcess();
        if (process is null)
            return null;
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    public static void Import(string csvPath, string? executablePath)
    {
        if (!File.Exists(csvPath))
            throw new FileNotFoundException("ECRIT.CSV est introuvable.", csvPath);

        var process = FindRunningProcess();
        if (process is null)
        {
            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                throw new FileNotFoundException(
                    "Oxygène n'est pas ouvert et le chemin vers oxygovl.exe n'est pas configuré.",
                    executablePath ?? string.Empty);
            Process.Start(new ProcessStartInfo(executablePath) { UseShellExecute = true });
        }

        var root = WaitForRootWindow();
        SetForegroundWindow(new IntPtr(root.Current.NativeWindowHandle));
        EnsureImportView(root);

        var fileField = FindFileField(root);
        if (fileField is null)
        {
            SelectOxygeneFormat(root);
            var importButton = FindImportButton(root);
            Click(importButton);
            fileField = WaitForElement(() => FindFileField(root),
                TimeSpan.FromSeconds(15), "Le dialogue d'import d'Oxygène ne s'est pas ouvert.");
        }

        ValidateImportFormat(root);
        SetValue(fileField, Path.GetFullPath(csvPath));
        TriggerImport(root, fileField);
        WaitForImportToFinish(root, TimeSpan.FromMinutes(2));
    }

    private static void EnsureImportView(AutomationElement root)
    {
        var tab = root.FindAll(TreeScope.Descendants,
                new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
                    new PropertyCondition(AutomationElement.NameProperty, ImportViewName)))
            .Cast<AutomationElement>()
            .FirstOrDefault(element => !element.Current.IsOffscreen);
        if (tab is null)
            throw new InvalidOperationException(
                "Ouvrez une fois l'écran « Importation de données » dans Oxygène, puis relancez l'envoi.");
        if (tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern))
            ((SelectionItemPattern)pattern).Select();
    }

    private static AutomationElement FindImportButton(AutomationElement root)
    {
        var candidates = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, ImportListButtonId))
            .Cast<AutomationElement>()
            .Where(element => !element.Current.IsOffscreen && element.Current.BoundingRectangle.Width > 100)
            .ToList();
        var button = candidates.OrderByDescending(element => element.Current.BoundingRectangle.X).FirstOrDefault();
        return button ?? throw new InvalidOperationException(
            "Le bouton Importer d'Oxygène est introuvable dans l'écran « Importation de données ».");
    }

    private static void SelectOxygeneFormat(AutomationElement root)
    {
        var grid = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, "4098"))
            .Cast<AutomationElement>()
            .Where(element => !element.Current.IsOffscreen)
            .Where(element => element.Current.BoundingRectangle.Width > 600
                && element.Current.BoundingRectangle.Height > 300)
            .OrderByDescending(element => element.Current.BoundingRectangle.Width)
            .FirstOrDefault();
        if (grid is null)
            throw new InvalidOperationException(
                "La liste des formats d'import Oxygène est introuvable.");

        var bounds = grid.Current.BoundingRectangle;
        var x = checked((int)(bounds.Left + 220));
        var y = checked((int)(bounds.Top + 30));
        if (!SetCursorPos(x, y))
            throw new InvalidOperationException("Impossible de sélectionner le format Oxygène.");
        mouse_event(LeftButtonDown, 0, 0, 0, UIntPtr.Zero);
        mouse_event(LeftButtonUp, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(200);
    }

    private static AutomationElement? FindVisibleElementById(AutomationElement root, string automationId)
    {
        return root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, automationId))
            .Cast<AutomationElement>()
            .Where(element => !element.Current.IsOffscreen && element.Current.BoundingRectangle.Width > 0)
            .OrderByDescending(element => element.Current.BoundingRectangle.Width)
            .FirstOrDefault();
    }

    private static AutomationElement? FindFileField(AutomationElement root)
    {
        return root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, ImportDialogFileFieldId))
            .Cast<AutomationElement>()
            .Where(element => element.Current.ControlType == ControlType.Edit
                && !element.Current.IsOffscreen && element.Current.BoundingRectangle.Width > 0)
            .OrderByDescending(element => element.Current.BoundingRectangle.Width)
            .FirstOrDefault();
    }

    private static void SetValue(AutomationElement element, string value)
    {
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
        {
            ((ValuePattern)pattern).SetValue(value);
        }
        else
        {
            var handle = new IntPtr(element.Current.NativeWindowHandle);
            if (handle == IntPtr.Zero || SendMessage(handle, SetTextMessage, IntPtr.Zero, value) == IntPtr.Zero)
                throw new InvalidOperationException("Le champ du fichier ECRIT.CSV n'est pas modifiable dans Oxygène.");
        }

        Thread.Sleep(250);
        var actual = ReadValue(element);
        if (!string.Equals(actual, value, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Oxygène n'a pas accepté le chemin du fichier ECRIT.CSV (valeur affichée : « {actual} »).");
    }

    private static void TriggerImport(AutomationElement root, AutomationElement fileField)
    {
        var dialog = GetParentWindow(fileField);
        var execute = dialog.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            .Cast<AutomationElement>()
            .Where(element => !element.Current.IsOffscreen && element.Current.IsEnabled)
            .FirstOrDefault(element =>
            {
                var name = element.Current.Name;
                return name.Contains("Exécut", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Import", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("OK", StringComparison.OrdinalIgnoreCase);
            });
        if (execute is null)
            execute = FindVisibleElementById(root, ImportDialogExecuteId);
        if (execute is not null)
        {
            Click(execute);
            return;
        }

        Click(fileField);
        Thread.Sleep(150);
        Forms.SendKeys.SendWait("{ENTER}");
        Thread.Sleep(300);
        if (FindFileField(root) is not null)
            Forms.SendKeys.SendWait("{ENTER}");
    }

    private static AutomationElement GetParentWindow(AutomationElement element)
    {
        var current = element;
        var walker = TreeWalker.ControlViewWalker;
        while (walker.GetParent(current) is AutomationElement parent)
        {
            if (parent.Current.ControlType == ControlType.Window)
                return parent;
            current = parent;
        }
        return element;
    }

    private static void ValidateImportFormat(AutomationElement root)
    {
        var format = ReadValue(FindVisibleElementById(root, ImportDialogFormatId))?.Trim();
        if (!string.IsNullOrWhiteSpace(format)
            && !format.Contains("CSV", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Le format actif dans Oxygène n'est pas CSV. Sélectionnez une fois le format ECRIT CSV puis relancez.");
        var headerMode = ReadValue(FindVisibleElementById(root, ImportDialogHeaderModeId));
        if (!string.IsNullOrWhiteSpace(headerMode)
            && !headerMode.Contains("codes", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Le format Oxygène sélectionné n'utilise pas la ligne d'entête CODSOC...NUMCP2.");
    }

    private static string? ReadValue(AutomationElement? element)
    {
        if (element is null)
            return null;
        return element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)
            ? ((ValuePattern)pattern).Current.Value
            : element.Current.Name;
    }

    private static void Click(AutomationElement element)
    {
        if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
        {
            ((InvokePattern)invoke).Invoke();
            return;
        }

        var bounds = element.Current.BoundingRectangle;
        if (bounds.IsEmpty)
            throw new InvalidOperationException("Le bouton d'Oxygène n'est pas visible.");
        var x = checked((int)(bounds.Left + bounds.Width / 2));
        var y = checked((int)(bounds.Top + bounds.Height / 2));
        if (!SetCursorPos(x, y))
            throw new InvalidOperationException("Impossible de déplacer le pointeur dans Oxygène.");
        mouse_event(LeftButtonDown, 0, 0, 0, UIntPtr.Zero);
        mouse_event(LeftButtonUp, 0, 0, 0, UIntPtr.Zero);
    }

    private static void WaitForImportToFinish(AutomationElement root, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var missingFileDialog = root.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window))
                .Cast<AutomationElement>()
                .FirstOrDefault(element =>
                    element.Current.Name.Contains("réponse", StringComparison.OrdinalIgnoreCase)
                    || element.Current.Name.Contains("Oxygène", StringComparison.OrdinalIgnoreCase)
                    || element.FindAll(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                        .Cast<AutomationElement>()
                        .Any(text => text.Current.Name.Contains("inexistant", StringComparison.OrdinalIgnoreCase)));
            if (missingFileDialog is not null)
            {
                var message = missingFileDialog.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                    .Cast<AutomationElement>()
                    .Select(text => text.Current.Name)
                    .FirstOrDefault(text => text.Contains("inexistant", StringComparison.OrdinalIgnoreCase));
                if (message is not null)
                {
                    var yes = missingFileDialog.FindAll(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                        .Cast<AutomationElement>()
                        .FirstOrDefault(button =>
                            button.Current.Name.Equals("Oui", StringComparison.OrdinalIgnoreCase));
                    if (yes is null)
                        throw new InvalidOperationException(
                            $"Oxygène demande une confirmation : {message}");
                    Click(yes);
                    Thread.Sleep(300);
                    continue;
                }
            }
            var dialog = root.FindAll(TreeScope.Descendants, new PropertyCondition(
                    AutomationElement.NameProperty, "Erreur d'import Oxygène"))
                .Cast<AutomationElement>()
                .FirstOrDefault(element => !element.Current.IsOffscreen);
            if (dialog is not null)
            {
                var errorText = dialog.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                    .Cast<AutomationElement>()
                    .Select(element => element.Current.Name)
                    .FirstOrDefault(text => text.Length > 0);
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(errorText)
                        ? "Oxygène affiche une erreur pendant l'import. Corrigez-la avant de relancer."
                        : $"Oxygène affiche une erreur pendant l'import : {errorText}");
            }
            if (FindFileField(root) is null)
                return;
            Thread.Sleep(150);
        }
        throw new TimeoutException(
            "Oxygène n'a pas terminé ou affiche encore une boîte de dialogue. Vérifiez son écran avant de relancer.");
    }

    private static AutomationElement WaitForRootWindow()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var process = FindRunningProcess();
            if (process is not null && process.MainWindowHandle != IntPtr.Zero)
            {
                try
                {
                    var window = AutomationElement.FromHandle(process.MainWindowHandle);
                    if (window.Current.Name.StartsWith("Oxygène", StringComparison.OrdinalIgnoreCase))
                        return window;
                }
                catch (Win32Exception)
                {
                }
            }
            Thread.Sleep(250);
        }
        throw new InvalidOperationException(
            "Oxygène ne s'est pas ouvert sur un dossier comptable. Ouvrez le dossier puis relancez l'envoi.");
    }

    private static Process? FindRunningProcess()
    {
        return Process.GetProcessesByName(ProcessName)
            .Where(process => !process.HasExited)
            .FirstOrDefault(process => process.MainWindowHandle != IntPtr.Zero);
    }

    private static AutomationElement WaitForElement(
        Func<AutomationElement?> finder, TimeSpan timeout, string error)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var element = finder();
            if (element is not null)
                return element;
            Thread.Sleep(150);
        }
        throw new TimeoutException(error);
    }
}
