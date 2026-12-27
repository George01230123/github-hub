using System.Security;
using System.Windows;
using System.Windows.Controls;
namespace GitHubHub.App.Controls;

public static class SecurePasswordBinding
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached("Value", typeof(SecureString), typeof(SecurePasswordBinding), new PropertyMetadata(null, OnChanged));
    private static readonly DependencyProperty UpdatingProperty = DependencyProperty.RegisterAttached("Updating", typeof(bool), typeof(SecurePasswordBinding), new PropertyMetadata(false));
    public static SecureString? GetValue(DependencyObject target) => (SecureString?)target.GetValue(ValueProperty);
    public static void SetValue(DependencyObject target, SecureString? value) => target.SetValue(ValueProperty, value);
    private static void OnChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not PasswordBox box) return;
        box.PasswordChanged -= PasswordChanged;
        if (!(bool)box.GetValue(UpdatingProperty) && args.NewValue is SecureString { Length: 0 }) box.Clear();
        box.PasswordChanged += PasswordChanged;
    }
    private static void PasswordChanged(object sender, RoutedEventArgs args)
    {
        var box = (PasswordBox)sender;
        box.SetValue(UpdatingProperty, true);
        try { using var password = box.SecurePassword; box.SetCurrentValue(ValueProperty, password.Copy()); }
        finally { box.SetValue(UpdatingProperty, false); }
    }
}
