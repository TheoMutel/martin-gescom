using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace OxygeneUsbImport;

internal static class OxygeneAutomation
{
    private const string ProcessName = "oxygovl";
    private const string ImportViewName = "Importation de données";
    private const string ImportDialogFileFieldId = "4100";
    private const string ImportDialogFormatId = "4123";
    private const string ImportDialogHeaderModeId = "4126";
    private const string ImportListButtonId = "4103";
    private const int FecFormatRowOffset = 78;

    private const uint LeftButtonDown = 0x0002;
    private const uint LeftButtonUp = 0x0004;
    private const uint SetTextMessage = 0x000C;
    private const uint ButtonClickMessage = 0x00F5;
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(
        IntPtr window, uint message, IntPtr parameter, string text);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendButtonMessage(
        IntPtr window, uint message, IntPtr wParameter, IntPtr lParameter);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(
        IntPtr window, EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(
        IntPtr window, System.Text.StringBuilder text, int maximumCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(
        IntPtr window, System.Text.StringBuilder name, int maximumCount);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr window);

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

    public static void Import(string fecPath, string? executablePath)
    {
        if (!File.Exists(fecPath))
            throw new FileNotFoundException("FEC.CSV est introuvable.", fecPath);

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

        var currentFileField = FindFileField(root);
        if (currentFileField is not null)
            CloseImportDialog(currentFileField);

        SelectFecFormat(root);
        var fileField = WaitForElement(() => FindFileField(root),
            TimeSpan.FromSeconds(15), "Le dialogue d'import d'Oxygène ne s'est pas ouvert.");

        ValidateFecFormat(root);
        SetValue(fileField, Path.GetFullPath(fecPath));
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

    private static void SelectFecFormat(AutomationElement root)
    {
        SelectAllFormats(root);
        var grid = FindFormatGrid(root);
        var bounds = grid.Current.BoundingRectangle;
        var x = checked((int)(bounds.Left + 220));
        ClickAt(x, checked((int)(bounds.Top + FecFormatRowOffset)));
        Thread.Sleep(150);
        Click(FindImportButton(root));
        var fileField = WaitForElement(() => FindFileField(root), TimeSpan.FromSeconds(5),
            "Le dialogue « Import écritures format FEC » ne s'est pas ouvert.");
        if (!ConfigureFecFormat(fileField))
        {
            CloseImportDialog(fileField);
            throw new InvalidOperationException(
                "La ligne sélectionnée n'est pas « Import écritures format FEC ». Vérifiez qu'Oxygène affiche tous les formats.");
        }
    }

    private static AutomationElement FindFormatGrid(AutomationElement root)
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
        return grid;
    }

    private static void SelectAllFormats(AutomationElement root)
    {
        var filter = root.FindAll(TreeScope.Descendants,
                new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "4097")))
            .Cast<AutomationElement>()
            .FirstOrDefault(element => !element.Current.IsOffscreen
                && element.Current.BoundingRectangle.Width > 500);
        if (filter is null)
            return;
        if (filter.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
        {
            ((ValuePattern)pattern).SetValue("Tous les formats");
            Thread.Sleep(250);
        }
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
        var fields = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))
            .Cast<AutomationElement>()
            .Where(element => !element.Current.IsOffscreen
                && element.Current.BoundingRectangle.Width > 250
                && GetParentWindow(element).Current.Name.Equals(
                    ImportViewName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return fields
            .OrderByDescending(element =>
            {
                var value = ReadValue(element) ?? string.Empty;
                return value.Contains(".csv", StringComparison.OrdinalIgnoreCase) ? 2
                    : element.Current.AutomationId is ImportDialogFileFieldId or "4099" ? 1
                    : 0;
            })
            .ThenByDescending(element => element.Current.BoundingRectangle.Width)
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
                throw new InvalidOperationException(                "Le champ du fichier FEC.CSV n'est pas modifiable dans Oxygène.");
        }

        Thread.Sleep(250);
        var actual = ReadValue(element);
        if (!string.Equals(actual, value, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Oxygène n'a pas accepté le chemin du fichier FEC.CSV (valeur affichée : « {actual} »).");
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
                    || name.Contains("Valider", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("OK", StringComparison.OrdinalIgnoreCase);
            });
        if (execute is null)
            execute = dialog.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                .Cast<AutomationElement>()
                .FirstOrDefault(element =>
                    element.Current.Name.Equals("Valider", StringComparison.OrdinalIgnoreCase));
        if (execute is not null && execute.Current.ControlType == ControlType.Button)
        {
            Click(execute);
            return;
        }

        var dialogHandle = new IntPtr(dialog.Current.NativeWindowHandle);
        if (ClickNativeButton(dialogHandle, "Valider", allowLastVisibleButton: false))
            return;

        var dialogBounds = dialog.Current.BoundingRectangle;
        if (dialogBounds.IsEmpty)
            throw new InvalidOperationException("Le dialogue FEC d'Oxygène n'est pas visible.");
        ClickAt(
            checked((int)(dialogBounds.Left + dialogBounds.Width * 0.92)),
            checked((int)(dialogBounds.Top + dialogBounds.Height * 0.76)));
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

    private static void ValidateFecFormat(AutomationElement root)
    {
        var fileField = FindFileField(root);
        if (!ConfigureFecFormat(fileField))
            throw new InvalidOperationException(
                $"Le format actif dans Oxygène n'est pas FEC (détecté : « {GetImportFormat(fileField)} »).");
    }

    private static string GetImportFormat(AutomationElement? fileField)
    {
        if (fileField is null)
            return string.Empty;
        var values = GetParentWindow(fileField).FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit))
            .Cast<AutomationElement>()
            .Select(ReadValue)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToList();
        return values.FirstOrDefault(value =>
                   value.Contains("FEC", StringComparison.OrdinalIgnoreCase))
            ?? values.FirstOrDefault(value =>
                value.Contains("OXY", StringComparison.OrdinalIgnoreCase)
                || value.Equals("CSV", StringComparison.OrdinalIgnoreCase))
            ?? string.Empty;
    }

    private static bool IsFecFormatName(string value) =>
        value.Contains("FEC", StringComparison.OrdinalIgnoreCase)
        || value.Contains("PIPE", StringComparison.OrdinalIgnoreCase);

    private static bool ConfigureFecFormat(AutomationElement? fileField)
    {
        if (fileField is null)
            return false;
        var formatField = GetParentWindow(fileField).FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, ImportDialogFormatId))
            .Cast<AutomationElement>()
            .FirstOrDefault(element => !element.Current.IsOffscreen);
        var format = ReadValue(formatField)?.Trim() ?? string.Empty;
        if (IsFecFormatName(format))
            return true;
        if (!format.Equals("EXCEL1", StringComparison.OrdinalIgnoreCase)
            || formatField is null
            || !formatField.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
            return false;
        try
        {
            ((ValuePattern)pattern).SetValue("PIPE");
            Thread.Sleep(250);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        return ReadValue(formatField)?.Trim().Equals("PIPE", StringComparison.OrdinalIgnoreCase) == true;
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

    private static void ClickAt(int x, int y)
    {
        if (!SetCursorPos(x, y))
            throw new InvalidOperationException("Impossible de déplacer le pointeur dans Oxygène.");
        mouse_event(LeftButtonDown, 0, 0, 0, UIntPtr.Zero);
        mouse_event(LeftButtonUp, 0, 0, 0, UIntPtr.Zero);
    }

    private static void CloseImportDialog(AutomationElement fileField)
    {
        var dialog = GetParentWindow(fileField);
        var close = dialog.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            .Cast<AutomationElement>()
            .FirstOrDefault(button =>
            {
                var name = button.Current.Name.Trim();
                return name.Equals("Annuler", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Fermer", StringComparison.OrdinalIgnoreCase);
            });
        if (close is not null)
        {
            Click(close);
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (DateTime.UtcNow < deadline && FindFileField(dialog) is not null)
                Thread.Sleep(100);
        }
    }

    private static void WaitForImportToFinish(AutomationElement root, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        var observedImportDialog = false;
        DateTime? closedAt = null;
        DateTime? validatedReportAt = null;
        while (DateTime.UtcNow < deadline)
        {
            var reportVisible = false;
            var blockingModalVisible = false;
            foreach (var modal in FindOxygeneModalWindows(root))
            {
                var message = modal.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
                    .Cast<AutomationElement>()
                    .Select(element => element.Current.Name)
                    .Where(text => !string.IsNullOrWhiteSpace(text))
                    .DefaultIfEmpty(modal.Current.Name)
                    .Aggregate((left, right) => left + " " + right);

                var isFailure = message.Contains("structure", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("incohérent", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("erreur", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("impossible", StringComparison.OrdinalIgnoreCase);
                var isSuccess = message.Contains("import terminé", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("import réussi", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("importation terminée", StringComparison.OrdinalIgnoreCase);
                var isWarning = message.Contains("quantité", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("renseignée", StringComparison.OrdinalIgnoreCase);
                var isConfirmation = message.Contains("confirmez-vous", StringComparison.OrdinalIgnoreCase);
                var isReport = message.Contains("compte-rendu", StringComparison.OrdinalIgnoreCase)
                    || modal.Current.Name.Contains("compte-rendu", StringComparison.OrdinalIgnoreCase)
                    || modal.Current.Name.Contains("Visualisation", StringComparison.OrdinalIgnoreCase);

                if (isFailure)
                {
                    ClickModalConfirmation(modal);
                    throw new InvalidOperationException($"Oxygène a refusé l'import : {message.Trim()}");
                }
                if (isSuccess)
                {
                    ClickModalConfirmation(modal);
                    return;
                }
                if (isWarning)
                {
                    blockingModalVisible = true;
                    ClickModalConfirmation(modal);
                    if (validatedReportAt is not null)
                        validatedReportAt = DateTime.UtcNow;
                    Thread.Sleep(250);
                    break;
                }
                if (isConfirmation)
                {
                    blockingModalVisible = true;
                    ClickModalConfirmation(modal);
                    if (validatedReportAt is not null)
                        validatedReportAt = DateTime.UtcNow;
                    Thread.Sleep(250);
                    break;
                }
                if (isReport)
                {
                    reportVisible = true;
                    var validate = modal.FindAll(TreeScope.Descendants,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                        .Cast<AutomationElement>()
                        .FirstOrDefault(button =>
                            button.Current.Name.Contains("Valider", StringComparison.OrdinalIgnoreCase));
                    if (validate is not null)
                    {
                        Click(validate);
                        validatedReportAt = validatedReportAt ?? DateTime.UtcNow;
                        Thread.Sleep(250);
                        break;
                    }
                    var nativeHandle = new IntPtr(modal.Current.NativeWindowHandle);
                    if (ClickNativeButton(nativeHandle, "Valider", allowLastVisibleButton: false))
                    {
                        validatedReportAt = validatedReportAt ?? DateTime.UtcNow;
                        Thread.Sleep(250);
                        break;
                    }
                    var bounds = modal.Current.BoundingRectangle;
                    if (!bounds.IsEmpty)
                    {
                        ClickAt(
                            checked((int)(bounds.Left + bounds.Width * 0.62)),
                            checked((int)(bounds.Bottom - 30)));
                        validatedReportAt = validatedReportAt ?? DateTime.UtcNow;
                        Thread.Sleep(250);
                        break;
                    }
                }
            }

            if (validatedReportAt is not null
                && !reportVisible
                && !blockingModalVisible
                && DateTime.UtcNow - validatedReportAt.Value >= TimeSpan.FromSeconds(2))
                return;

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

            var fileField = FindFileField(root);
            if (fileField is not null)
            {
                observedImportDialog = true;
                closedAt = null;
            }
            else if (observedImportDialog)
            {
                closedAt ??= DateTime.UtcNow;
            }

            if (validatedReportAt is null
                && closedAt is not null
                && DateTime.UtcNow - closedAt.Value >= TimeSpan.FromSeconds(2))
                return;
            Thread.Sleep(150);
        }
        throw new TimeoutException(
            "Oxygène n'a pas terminé ou affiche encore une boîte de dialogue. Vérifiez son écran avant de relancer.");
    }

    private static bool ClickNativeButton(IntPtr parent, string text, bool allowLastVisibleButton = true)
    {
        if (parent == IntPtr.Zero)
            return false;
        IntPtr found = IntPtr.Zero;
        var buttons = new List<IntPtr>();
        EnumChildWindows(parent, (window, _) =>
        {
            var builder = new System.Text.StringBuilder(256);
            GetWindowText(window, builder, builder.Capacity);
            var className = new System.Text.StringBuilder(256);
            GetClassName(window, className, className.Capacity);
            if (className.ToString().Contains("BUTTON", StringComparison.OrdinalIgnoreCase)
                && IsWindowVisible(window) && IsWindowEnabled(window))
                buttons.Add(window);
            if (builder.ToString().Equals(text, StringComparison.OrdinalIgnoreCase))
                found = window;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        if (found == IntPtr.Zero && allowLastVisibleButton)
            found = buttons.LastOrDefault();
        if (found == IntPtr.Zero)
            return false;
        SendButtonMessage(found, ButtonClickMessage, IntPtr.Zero, IntPtr.Zero);
        return true;
    }

    private static IEnumerable<AutomationElement> FindOxygeneModalWindows(AutomationElement root)
    {
        var processId = root.Current.ProcessId;
        var descendants = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window))
            .Cast<AutomationElement>()
            .Where(element => !element.Current.IsOffscreen);
        var topLevel = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition)
            .Cast<AutomationElement>()
            .Where(element => element.Current.ProcessId == processId
                && element != root
                && !element.Current.IsOffscreen);
        return descendants.Concat(topLevel).DistinctBy(element =>
            string.Join(':', element.GetRuntimeId())).ToList();
    }

    private static void ClickModalConfirmation(AutomationElement modal)
    {
        var confirmation = modal.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
            .Cast<AutomationElement>()
            .FirstOrDefault(button =>
            {
                var name = button.Current.Name.Trim();
                return name.Equals("OK", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Ok", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Oui", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Valider", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Continuer", StringComparison.OrdinalIgnoreCase);
            });
        if (confirmation is not null)
            Click(confirmation);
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
        if (string.IsNullOrEmpty(error))
            return null!;
        throw new TimeoutException(error);
    }
}
