using System.Windows;

namespace MmcssTweaker.App;

public enum Notice { Welcome, Applied, Discard, Revert, ConfirmReset }

public partial class NoticeDialog : Window
{
    private readonly Strings labels;
    public Notice Kind { get; private set; }

    public NoticeDialog(Window? owner, Strings labels, Notice kind)
    {
        InitializeComponent();
        this.labels = labels;
        DataContext = labels;
        if (owner == null) WindowStartupLocation = WindowStartupLocation.CenterScreen;
        else
        {
            Owner = owner;
            if (owner.Resources.Contains("ShellBrush")) Resources["ShellBrush"] = owner.Resources["ShellBrush"];
        }
        Display(kind);
    }

    private void Display(Notice kind)
    {
        Kind = kind;
        if (kind is Notice.Discard or Notice.Revert or Notice.ConfirmReset)
        {
            Heading.Text = labels[kind + "Title"];
            Body.Text = labels[kind.ToString()];
            ContinueButton.Visibility = Visibility.Visible;
            ContinueButton.Content = labels["Cancel"];
            ContinueButton.MinWidth = 96;
            ContinueButton.IsCancel = true;
            Primary.IsDefault = false;
            ContinueButton.IsDefault = true;
            Primary.Content = labels[kind switch
            {
                Notice.Revert => "Restore",
                Notice.ConfirmReset => "ResetAction",
                _ => "DiscardAction"
            }];
            return;
        }
        Heading.Text = labels[kind.ToString()];
        Body.Text = labels[kind + "Body"];
        if (kind == Notice.Welcome)
        {
            Width = 510;
            ContinueButton.Visibility = Visibility.Visible;
            Primary.Content = labels["OpenDocumentation"];
        }
        else
        {
            ContinueButton.Visibility = Visibility.Collapsed;
            Primary.Content = "OK";
        }
    }

    private void Accept(object sender, RoutedEventArgs args)
    {
        if (Kind == Notice.Applied) Close();
        else DialogResult = true;
    }

    private void Dismiss(object sender, RoutedEventArgs args) => Close();
}
