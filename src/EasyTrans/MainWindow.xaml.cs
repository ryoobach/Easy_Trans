using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EasyTrans;

public partial class MainWindow : Window
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _scanTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly string _settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Easy_Trans", "conversations.json");
    private readonly ObservableCollection<ConversationSetting> _conversations = new();
    private readonly Dictionary<string, ConversationSetting> _saved = new(StringComparer.OrdinalIgnoreCase);
    private bool _scanning;

    public MainWindow()
    {
        InitializeComponent();
        ConversationGrid.ItemsSource = _conversations;
        ConversationGrid.Columns[2].SetValue(DataGridComboBoxColumn.ItemsSourceProperty, Languages.All);
        LoadSettings();
        _scanTimer.Tick += (_, _) => ScanKakaoTalk();
        Loaded += async (_, _) => await CheckTranslationServerAsync();
        Closed += (_, _) => SaveSettings();
    }

    private async Task CheckTranslationServerAsync()
    {
        try
        {
            using var response = await Http.GetAsync("http://192.168.0.102:8000/health");
            ServerStatusText.Text = response.IsSuccessStatusCode ? "번역 서버 연결됨" : "번역 서버 응답 오류";
        }
        catch { ServerStatusText.Text = "번역 서버 연결 안 됨"; }
    }

    private void KakaoConnect_Click(object sender, RoutedEventArgs e)
    {
        _scanning = !_scanning;
        if (_scanning)
        {
            KakaoConnectButton.Content = "카카오톡 감지 중지";
            ScanKakaoTalk();
            _scanTimer.Start();
            ActivityText.Text = "카카오톡의 활성 대화창을 감지합니다. 창을 열거나 닫으면 목록이 자동 갱신됩니다.";
        }
        else
        {
            _scanTimer.Stop();
            KakaoConnectButton.Content = "카카오톡 감지 시작";
            ActivityText.Text = "대화창 감지를 중지했습니다.";
        }
    }

    private void ScanKakaoTalk()
    {
        var active = Process.GetProcessesByName("KakaoTalk")
            .Where(p => !p.HasExited)
            .Select(p => { try { return p.MainWindowTitle?.Trim() ?? ""; } catch { return ""; } })
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var old in _conversations.Where(c => c.Messenger == "카카오톡" && !active.Contains(c.Title)).ToList())
            _conversations.Remove(old);

        foreach (var title in active)
        {
            if (_conversations.Any(c => c.Messenger == "카카오톡" && c.Title.Equals(title, StringComparison.OrdinalIgnoreCase))) continue;
            var key = "KakaoTalk|" + title;
            if (!_saved.TryGetValue(key, out var setting))
            {
                setting = new ConversationSetting { Messenger = "카카오톡", Title = title, Key = key, TargetLanguage = "en" };
                _saved[key] = setting;
            }
            _conversations.Add(setting);
        }
        SaveSettings();
    }

    private void LoadSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            if (!File.Exists(_settingsPath)) return;
            var items = JsonSerializer.Deserialize<List<ConversationSetting>>(File.ReadAllText(_settingsPath)) ?? new();
            foreach (var item in items) _saved[item.Key] = item;
        }
        catch { ActivityText.Text = "이전 대화방 설정을 읽지 못했습니다. 새 설정 파일로 시작합니다."; }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_saved.Values.ToList(), new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

public sealed class ConversationSetting
{
    public string Key { get; set; } = "";
    public string Messenger { get; set; } = "";
    public string Title { get; set; } = "";
    public string TargetLanguage { get; set; } = "en";
}

public sealed class LanguageOption
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public static class Languages
{
    public static ObservableCollection<LanguageOption> All { get; } = new()
    {
        new() { Code = "en", Name = "영어" },
        new() { Code = "lo", Name = "라오스어" },
        new() { Code = "th", Name = "태국어" },
        new() { Code = "vi", Name = "베트남어" }
    };
}