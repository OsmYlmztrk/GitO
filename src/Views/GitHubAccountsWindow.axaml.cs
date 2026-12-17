using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Accounts = SourceGit.Commands.GitHubAccounts;

namespace SourceGit.Views;

public partial class GitHubAccountsWindow : Window
{
    private readonly Accounts _git;
    private readonly List<Accounts.Target> _targets = [];
    private readonly Action<string> _label;
    private Accounts.Target Current => _targets[Targets.SelectedIndex];
    private bool _busy;

    public GitHubAccountsWindow() => InitializeComponent();

    public GitHubAccountsWindow(ViewModels.Repository repo, Action<string> label) : this()
    {
        _git = new(repo.FullPath);
        _label = label;
        foreach (var remote in repo.Remotes)
        {
            if (Accounts.Parse(remote.Name, remote.URL) is { } fetch)
                _targets.Add(fetch);
            if (remote.PushURL != remote.URL && Accounts.Parse(remote.Name + " · Push", remote.PushURL) is { } push)
                _targets.Add(push);
        }

        Targets.ItemsSource = _targets.Select(t => t.Name + "   ·   " + new Uri(t.Url).AbsolutePath.TrimStart('/')).ToArray();
        Targets.SelectedIndex = Math.Max(0, _targets.FindIndex(t => t.Name == repo.Settings.DefaultRemote));
        Targets.SelectionChanged += (_, _) => Refresh(null, null);
        Opened += (_, _) => Refresh(null, null);
    }

    private async Task Run(Func<Task<string>> operation)
    {
        if (_busy) return;
        if (_targets.Count == 0 || Targets.SelectedIndex < 0)
        {
            Notice.Text = "Bu depoda GitHub HTTPS bağlantısı yok. SSH ayarları değişmedi.";
            Reset.IsVisible = false;
            Login.IsEnabled = false;
            return;
        }
        _busy = true;
        Rows.IsEnabled = Targets.IsEnabled = Reset.IsEnabled = Login.IsEnabled = false;
        Notice.Text = "Kontrol ediliyor…";
        try
        {
            var result = await operation();
            var state = await _git.ReadAsync(Current);
            var names = state.Accounts.ToList();
            if (Accounts.Valid(state.Selected) && !names.Contains(state.Selected, StringComparer.OrdinalIgnoreCase))
                names.Insert(0, state.Selected);
            Author.Text = $"Commit yazarı   ·   {state.Author}     /     GitHub seçimi yazarı değiştirmez";
            Reset.IsVisible = state.HasOverride && Current.Login.Length == 0;
            Rows.Children.Clear();
            foreach (var name in names)
                AddRow(name, state.Accounts.Contains(name, StringComparer.OrdinalIgnoreCase),
                    string.Equals(name, state.Selected, StringComparison.OrdinalIgnoreCase));
            _label(Accounts.Valid(state.Selected) ? "GitHub · @" + state.Selected : "GitHub");
            Notice.Text = result ?? (!state.ManagerAvailable ? "Git Credential Manager hesaplarını okuyamadım." :
                Current.Login.Length > 0 ? "Kullanıcı adı uzak depo adresinde sabitlenmiş." :
                "Hesap seçimi bu deponun github.com bağlantıları için geçerlidir. Test yalnızca okuma erişimini denetler.");
        }
        catch (Exception) { Notice.Text = "GitHub kontrolü tamamlanamadı. Git ve ağ ayarlarını kontrol et."; }
        finally
        {
            Rows.IsEnabled = Targets.IsEnabled = Reset.IsEnabled = Login.IsEnabled = true;
            _busy = false;
        }
    }

    private void AddRow(string name, bool saved, bool selected)
    {
        var body = new StackPanel { Spacing = 6 };
        body.Children.Add(new TextBlock { Text = "@" + name + (selected ? "    ·    Seçili" : ""), FontWeight = FontWeight.SemiBold });
        body.Children.Add(new TextBlock { Text = saved ? "Kayıtlı hesap" : "Oturum bulunamadı", Opacity = 0.8 });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        void AddAction(string text, Func<Task<string>> action)
        {
            var button = new Button { Content = text, Padding = new Avalonia.Thickness(10, 5) };
            button.Click += async (_, _) => await Run(action);
            buttons.Children.Add(button);
        }
        if (saved)
        {
            AddAction("Bağlantıyı test et", () => Test(name));
            if (!selected && Current.Login.Length == 0)
                AddAction("Bu depoda kullan", async () =>
                {
                    if (!await _git.TestAsync(Current, name)) return "Okuma erişimi doğrulanamadı. Hesap değiştirilmedi.";
                    if (!await _git.SelectAsync(name)) return "Depo ayarı kaydedilemedi.";
                    var actual = await _git.ReadAsync(Current);
                    return string.Equals(actual.Selected, name, StringComparison.OrdinalIgnoreCase)
                        ? $"@{name} seçildi. Okuma testi geçti." : "Daha özel bir Git ayarı bu seçimi geçersiz kılıyor.";
                });
        }
        AddAction(saved ? "Yeniden giriş" : "Giriş yap", () => SignIn(name));
        if (!saved) AddAction("Cihaz koduyla giriş", () => SignIn(name, true));
        body.Children.Add(buttons);
        Rows.Children.Add(new Border { Child = body, Padding = new Avalonia.Thickness(12), CornerRadius = new Avalonia.CornerRadius(6),
            BorderThickness = new Avalonia.Thickness(1), BorderBrush = new SolidColorBrush(selected ? Color.Parse("#6099E8") : Color.Parse("#80808080")) });
    }

    private async Task<string> Test(string name) => await _git.TestAsync(Current, name)
        ? $"@{name} ile okuma testi geçti. Yazma yetkisi sınanmadı."
        : $"@{name} ile okuma doğrulanamadı. Hesabı, ağ bağlantısını ve kuruluş izinlerini kontrol et.";

    private async Task<string> SignIn(string name, bool device = false)
    {
        Notice.Text = device
            ? $"Gizli pencerede github.com/login/device adresini aç. Terminaldeki kodu girip @{name} hesabını onayla."
            : $"GitHub’da @{name} hesabını onayla. GitO kendiliğinden tekrar denemeyecek.";
        var error = await _git.LoginAsync(Current, name, device);
        if (error != null) return error;
        Login.Text = "";
        return await Test(name);
    }

    private async void Add(object sender, RoutedEventArgs e) => await Run(() => SignIn(Login.Text?.Trim().TrimStart('@')));
    private async void Refresh(object sender, RoutedEventArgs e) => await Run(() => Task.FromResult<string>(null));
    private async void UseDefault(object sender, RoutedEventArgs e) => await Run(async () =>
        await _git.SelectAsync(null) ? "Yerel GitHub kullanıcı tercihi kaldırıldı." : "Tercih kaldırılamadı.");
    private void Dismiss(object sender, RoutedEventArgs e) => Close();
}
