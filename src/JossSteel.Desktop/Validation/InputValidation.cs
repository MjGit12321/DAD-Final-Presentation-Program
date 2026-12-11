using System.Globalization;
using System.Net.Mail;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using JossSteel.Desktop.ViewModels;
using JossSteel.Application;

namespace JossSteel.Desktop.Validation;

// Shows inline field errors without changing draft text or save rules.
public sealed class InputValidation : AvaloniaObject
{
    public static readonly AttachedProperty<string> RuleProperty =
        AvaloniaProperty.RegisterAttached<InputValidation, TextBox, string>("Rule", "");
    public static readonly AttachedProperty<bool> ValidateOnClickProperty =
        AvaloniaProperty.RegisterAttached<InputValidation, Button, bool>("ValidateOnClick");
    private static readonly AttachedProperty<bool> TouchedProperty =
        AvaloniaProperty.RegisterAttached<InputValidation, TextBox, bool>("Touched");

    static InputValidation()
    {
        ValidateOnClickProperty.Changed.AddClassHandler<Button>((button, _) =>
        {
            button.RemoveHandler(Button.ClickEvent, ValidateClick);
            if (GetValidateOnClick(button))
                button.AddHandler(Button.ClickEvent, ValidateClick, RoutingStrategies.Bubble);
        });
        RuleProperty.Changed.AddClassHandler<TextBox>((input, _) =>
        {
            input.TextChanged -= OnTextChanged;
            input.LostFocus -= OnLostFocus;
            input.DataContextChanged -= OnDataContextChanged;
            if (GetRule(input).Length > 0)
            {
                input.TextChanged += OnTextChanged;
                input.LostFocus += OnLostFocus;
                input.DataContextChanged += OnDataContextChanged;
            }
            Validate(input, false);
        });
    }

    public static string GetRule(TextBox input) => input.GetValue(RuleProperty);
    public static void SetRule(TextBox input, string value) => input.SetValue(RuleProperty, value);
    public static bool GetValidateOnClick(Button button) => button.GetValue(ValidateOnClickProperty);
    public static void SetValidateOnClick(Button button, bool value) => button.SetValue(ValidateOnClickProperty, value);

    public static void Reset(TextBox input)
    {
        input.SetValue(TouchedProperty, false);
        Validate(input, false);
    }

    private static void ValidateClick(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button button) return;
        var scope = (Control?)button.GetVisualAncestors().OfType<UserControl>().FirstOrDefault()
            ?? TopLevel.GetTopLevel(button);
        if (scope is null) return;
        TextBox? firstInvalid = null;
        foreach (var input in scope.GetVisualDescendants().OfType<TextBox>()
                     .Where(input => input.IsEffectivelyVisible && input.IsEffectivelyEnabled && !input.IsReadOnly && GetRule(input).Length > 0))
        {
            Validate(input, true);
            if (input.Tag is InputValidationState { HasError: true }) firstInvalid ??= input;
        }
        if (firstInvalid is null) return;
        args.Handled = true;
        firstInvalid.Focus();
        firstInvalid.BringIntoView();
    }

    private static void OnTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (sender is TextBox input) Validate(input, false);
    }

    private static void OnLostFocus(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if (sender is TextBox input) Validate(input, true);
    }

    private static void OnDataContextChanged(object? sender, EventArgs args)
    {
        if (sender is TextBox input)
        {
            input.SetValue(TouchedProperty, false);
            Validate(input, false);
        }
    }

    private static void Validate(TextBox input, bool showRequired)
    {
        if (showRequired) input.SetValue(TouchedProperty, true);
        showRequired |= input.GetValue(TouchedProperty);
        var rule = GetRule(input);
        var text = (input.Text ?? "").Trim();
        var error = rule.Length == 0 || (text.Length == 0 && (!showRequired || rule is "Email"))
            ? null : Check(rule, text, input.DataContext);
        if (input.Tag is not InputValidationState state)
        {
            state = new InputValidationState();
            input.Tag = state;
        }
        state.Error = error ?? "";
        state.HasError = error is not null;
    }

    private static string? Check(string rule, string text, object? context)
    {
        if (rule == "Address") return text.Length <= 250 ? null : "Use at most 250 characters.";
        if (rule == "Company") return text.Length <= 120 ? null : "Use at most 120 characters.";
        if (rule == "MaterialUnit")
            return text.Length is > 0 and <= 20 ? null : "Enter a unit (up to 20 characters).";
        if (rule == "ChangeReason" && context is EstimatesViewModel draft && !draft.RequiresChangeReason && text.Length == 0)
            return null;
        if (text.Length == 0) return "This field is required.";
        if (rule == "ChangeReason") return text.Length <= 250 ? null : "Use at most 250 characters.";
        if (rule == "Phone")
            return text.Length <= 40 && text.Any(char.IsDigit) &&
                text.All(c => char.IsDigit(c) || c is '+' or '-' or ' ' or '(' or ')')
                ? null : "Use digits, spaces, +, -, or parentheses (up to 40 characters).";
        if (rule == "Email")
            return text.Length <= 254 && MailAddress.TryCreate(text, out var address) &&
                address.Address == text && string.IsNullOrEmpty(address.DisplayName)
                ? null : "Enter a valid email address, such as name@example.com.";
        if (rule.StartsWith("Text", StringComparison.Ordinal) && int.TryParse(rule[4..], out var limit))
            return text.Length <= limit ? null : $"Use at most {limit} characters.";
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.CurrentCulture, out var value))
            return "Enter a number without letters, units, or currency symbols.";
        if (rule == "Discount")
        {
            var discountLimit = context is EstimatesViewModel estimate ? estimate.ValidationTotalCents
                : context is QuotationsViewModel quotation ? quotation.SelectedQuotation?.Value.CurrentCents : null;
            if (value < 0 || value > 10_000_000 || decimal.Round(value, 2) != value ||
                (context is QuotationsViewModel && value == 0) || (discountLimit.HasValue && value * 100 > discountLimit.Value))
                return "Enter a valid discount within the quotation total, with up to 2 decimal places.";
            return null;
        }
        if (rule is "PanelWidth" or "OpeningWidth")
        {
            if (value is < 0.1m or > 100m || decimal.Round(value, 3) != value)
                return "Use 0.1–100 metres, with up to 3 decimal places.";
            if (rule == "PanelWidth" && context is EstimatesViewModel { MaximumPanelWidth: { } maximum } && value > maximum)
                return maximum < 0.1m ? "Increase the project width to fit all panels."
                    : $"Use at most {maximum:0.###} m to leave room for the other panels.";
            if (rule == "OpeningWidth" && context is EstimatesViewModel { HasMultiplePanels: true } opening && value < opening.PanelCount * 0.1m)
                return $"Use at least {opening.PanelCount * 0.1m:0.###} m for {opening.PanelCount} panels.";
            return null;
        }
        return rule switch
        {
            "StockCut" => value is >= 0.1m and <= 6m && decimal.Round(value, 3) == value
                ? null : "Use a cut length of 0.1–6 m, with up to 3 decimal places.",
            "Dimension" => value is >= 0.1m and <= 100m && decimal.Round(value, 3) == value
                ? null : "Use 0.1–100 metres, with up to 3 decimal places.",
            "Money" => value is >= 0 and <= 10_000_000 && decimal.Round(value, 2) == value
                ? null : "Use 0–10,000,000 pesos, with up to 2 decimal places.",
            "Percent" => value is >= 0 and <= 100 && decimal.Round(value, 2) == value
                ? null : "Use 0–100%, with up to 2 decimal places.",
            "Takeoff" => QuantityError(value, context as TakeoffRow),
            "Quantity" => context is EstimatesViewModel { ExtraMaterial: { } selected } && BarrelStockPlanner.IsStock(selected.Value)
                ? value is >= 1 and <= 10_000 && decimal.Truncate(value) == value ? null : "Use a whole number of pieces from 1 to 10,000."
                : value is >= 0.001m and <= 10_000 && decimal.Round(value, 3) == value ? null : "Use 0.001–10,000, with up to 3 decimal places.",
            _ => null
        };
    }

    private static string? QuantityError(decimal value, TakeoffRow? row)
    {
        if (row?.IsSlat == true && value > 0 && row.CutLengthMetres > 0 && value > 200_000 / row.CutLengthMetres)
            return "The total slat length must not exceed 200,000 metres.";
        var whole = row is { IsSlat: true } || row?.IsPieceCount == true;
        var decimals = whole ? 0 : row?.Code == "BOTTOM" ? 1 : 3;
        var maximum = row?.IsSlat == true ? 200_000 : 10_000;
        return value > 0 && value <= maximum && decimal.Round(value, decimals) == value ? null
            : whole ? $"Use a whole number from 1 to {maximum:N0}."
            : $"Use a positive quantity up to {maximum:N0}, with up to {decimals} decimal place(s).";
    }
}

// TextBox.Tag exposes ordinary observable properties to deferred form templates.
public partial class InputValidationState : ObservableObject
{
    [ObservableProperty] private string error = "";
    [ObservableProperty] private bool hasError;
}
