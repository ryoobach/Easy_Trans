using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace EasyTrans;

public partial class MainWindow : Window
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer _scanTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _languageRefreshTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly string _settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Easy_Trans", "conversations.json");
    private readonly ObservableCollection<ConversationSetting> _conversations = new();
    private readonly Dictionary<string, ConversationSetting> _saved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _seenLines = new(StringComparer.OrdinalIgnoreCase);
    private OcrEngine? _ocrEngine;
    private bool _scanning;
    private bool _ocrBusy;

    public MainWindow()
    {
        InitializeComponent();
        ConversationGrid.ItemsSource = _conversations;
        ConversationGrid.Columns[2].SetValue(DataGridComboBoxColumn.ItemsSourceProperty, Languages.All);
        LoadSettings();
        _scanTimer.Tick += async (_, _) =>
        {
            ScanKakaoTalk();
            await PollKakaoTalkMessagesAsync();
        };
        Loaded += async (_, _) =>
        {
            await CheckTranslationServerAsync();
            await RefreshLanguagesAsync();
            _languageRefreshTimer.Tick += async (_, _) => await RefreshLanguagesAsync();
            _languageRefreshTimer.Start();
            _ocrEngine = OcrEngine.TryCreateFromUserProfileLanguages();
            OcrStatusText.Text = _ocrEngine == null
                ? "Windows OCR 언어가 설치되지 않았습니다. 한국어 OCR 언어 팩을 확인해 주세요."
                : "카카오톡 새 메시지 OCR 대기 중";
        };
        Closed += (_, _) => { _scanTimer.Stop(); _languageRefreshTimer.Stop(); SaveSettings(); };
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

    private async Task RefreshLanguagesAsync()
    {
        try
        {
            using var response = await Http.GetAsync("http://192.168.0.102:8000/languages");
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            JsonElement items = root;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("languages", out var languages)) items = languages;
                else if (root.TryGetProperty("supported_languages", out var supported)) items = supported;
            }

            var refreshed = new List<LanguageOption>();
            if (items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        var value = item.GetString();
                        if (!string.IsNullOrWhiteSpace(value)) refreshed.Add(new LanguageOption { Code = value, Name = value });
                    }
                    else if (item.ValueKind == JsonValueKind.Object)
                    {
                        var code = ReadJsonString(item, "code", "id", "value", "language");
                        var name = ReadJsonString(item, "name", "label", "display_name", "native_name");
                        if (!string.IsNullOrWhiteSpace(code)) refreshed.Add(new LanguageOption { Code = code, Name = string.IsNullOrWhiteSpace(name) ? code : name });
                    }
                }
            }
            if (refreshed.Count == 0) return;

            var selectedCodes = _conversations.ToDictionary(c => c.Key, c => c.TargetLanguage);
            Languages.All.Clear();
            foreach (var language in refreshed.GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
                Languages.All.Add(language);
            foreach (var conversation in _conversations)
                if (selectedCodes.TryGetValue(conversation.Key, out var code)) conversation.TargetLanguage = code;
            ConversationGrid.Items.Refresh();
            ServerStatusText.Text = $"번역 서버 연결됨 · 언어 {Languages.All.Count}개";
        }
        catch { }
    }

    private static string ReadJsonString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
            if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
        return "";
    }

    private void KakaoConnect_Click(object sender, RoutedEventArgs e)
    {
        _scanning = !_scanning;
        if (_scanning)
        {
            KakaoConnectButton.Content = "카카오톡 감지 중지";
            ScanKakaoTalk();
            _scanTimer.Start();
            ActivityText.Text = "새 외국어 메시지를 감지해 한국어 번역을 표시합니다.";
            _ = PollKakaoTalkMessagesAsync();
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

    private async Task PollKakaoTalkMessagesAsync()
    {
        if (_ocrBusy || _ocrEngine == null || !_scanning) return;
        _ocrBusy = true;
        try
        {
            foreach (var conversation in _conversations.Where(c => c.Messenger == "카카오톡").ToList())
            {
                var process = Process.GetProcessesByName("KakaoTalk")
                    .FirstOrDefault(p => !p.HasExited && string.Equals(SafeTitle(p), conversation.Title, StringComparison.OrdinalIgnoreCase));
                if (process == null || process.MainWindowHandle == IntPtr.Zero) continue;

                var lines = await ReadWindowTextAsync(process.MainWindowHandle);
                if (lines.Count == 0) continue;
                if (!_seenLines.TryGetValue(conversation.Key, out var seen))
                {
                    seen = new HashSet<string>(StringComparer.Ordinal);
                    _seenLines[conversation.Key] = seen;
                    foreach (var line in lines) seen.Add(NormalizeLine(line));
                    OcrStatusText.Text = $"{conversation.Title}: 새 메시지 감지 대기 중";
                    continue;
                }

                foreach (var line in lines)
                {
                    var normalized = NormalizeLine(line);
                    if (normalized.Length < 3 || !seen.Add(normalized)) continue;
                    if (seen.Count > 600) { seen.Clear(); seen.Add(normalized); }
                    if (ContainsKorean(normalized)) continue;

                    OcrStatusText.Text = $"{conversation.Title}: 번역 중...";
                    var translated = await TranslateIncomingAsync(normalized);
                    if (!string.IsNullOrWhiteSpace(translated))
                    {
                        LatestTranslationText.Text = $"{conversation.Title}\n{normalized}\n↓\n{translated}";
                        OcrStatusText.Text = "새 메시지 번역 완료";
                    }
                    else
                    {
                        OcrStatusText.Text = "번역 실패 - 원문은 전송하지 않았습니다.";
                    }
                }
            }
        }
        catch (Exception ex)
        {
            OcrStatusText.Text = "메시지 감지 오류: " + ex.Message;
        }
        finally { _ocrBusy = false; }
    }

    private static string SafeTitle(Process process)
    {
        try { return process.MainWindowTitle?.Trim() ?? ""; } catch { return ""; }
    }

    private static async Task<List<string>> ReadWindowTextAsync(IntPtr handle)
    {
        if (!GetWindowRect(handle, out var rect)) return new();
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width < 100 || height < 150) return new();

        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, bitmap.Size);

        using var memory = new MemoryStream();
        bitmap.Save(memory, ImageFormat.Png);
        var bytes = memory.ToArray();

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync();
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null) return new();
        var result = await engine.RecognizeAsync(softwareBitmap);
        return result.Lines
            .Select(line => string.Join(" ", line.Words.Select(word => word.Text)).Trim())
            .Where(line => line.Length >= 3)
            .ToList();
    }

    private async Task<string> TranslateIncomingAsync(string text)
    {
        try
        {
            var source = DetectLanguage(text);
            var payload = JsonSerializer.Serialize(new { text, source, target = "ko", back_translate = false });
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync("http://192.168.0.102:8000/translate", content);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return FindTranslation(document.RootElement);
        }
        catch { return ""; }
    }

    private static string FindTranslation(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.String) return root.GetString() ?? "";
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in new[] { "translated_text", "translation", "translated", "text", "result" })
                if (root.TryGetProperty(key, out var value))
                {
                    if (value.ValueKind == JsonValueKind.String) return value.GetString() ?? "";
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        var nested = FindTranslation(value);
                        if (!string.IsNullOrWhiteSpace(nested)) return nested;
                    }
                }
        }
        return "";
    }

    private static string DetectLanguage(string text)
    {
        if (text.Any(c => c >= '\u0E00' && c <= '\u0E7F')) return "th";
        if (text.Any(c => c >= '\u0E80' && c <= '\u0EFF')) return "lo";
        if (text.Any(c => "ăâđêôơưĂÂĐÊÔƠƯ".Contains(c)) || text.Count(c => "áàảãạấầẩẫậắằẳẵặéèẻẽẹếềểễệíìỉĩịóòỏõọốồổỗộớờởỡợúùủũụứừửữựýỳỷỹỵ".Contains(c)) > 1) return "vi";
        return "en";
    }

    private static bool ContainsKorean(string text) => text.Count(c => c >= '\uAC00' && c <= '\uD7A3') >= 2;
    private static string NormalizeLine(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private async void TranslateAndSend_Click(object sender, RoutedEventArgs e)
    {
        if (ConversationGrid.SelectedItem is not ConversationSetting conversation)
        {
            ActivityText.Text = "먼저 목록에서 카카오톡 대화방을 선택해 주세요.";
            return;
        }

        var process = Process.GetProcessesByName("KakaoTalk")
            .FirstOrDefault(p => !p.HasExited && string.Equals(SafeTitle(p), conversation.Title, StringComparison.OrdinalIgnoreCase));
        if (process == null || process.MainWindowHandle == IntPtr.Zero)
        {
            ActivityText.Text = "선택한 카카오톡 대화창을 찾지 못했습니다.";
            return;
        }

        try
        {
            var root = AutomationElement.FromHandle(process.MainWindowHandle);
            var edits = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            AutomationElement? input = null;
            double bottom = double.MinValue;
            foreach (AutomationElement edit in edits)
            {
                try
                {
                    if (!edit.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)) continue;
                    var value = ((ValuePattern)pattern).Current.Value;
                    var rect = edit.Current.BoundingRectangle;
                    if (rect.Bottom > bottom && !((ValuePattern)pattern).Current.IsReadOnly)
                    {
                        input = edit;
                        bottom = rect.Bottom;
                    }
                }
                catch { }
            }

            if (input == null || !input.TryGetCurrentPattern(ValuePattern.Pattern, out var inputPattern))
            {
                ActivityText.Text = "카카오톡 입력창을 찾지 못했습니다. 대화창을 열어 다시 시도해 주세요.";
                return;
            }

            var valuePattern = (ValuePattern)inputPattern;
            var original = valuePattern.Current.Value?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(original))
            {
                ActivityText.Text = "카카오톡 입력창에 보낼 문장을 먼저 입력해 주세요.";
                input.SetFocus();
                return;
            }

            var translated = original;
            if (SendModeBox.SelectedIndex != 2)
            {
                ActivityText.Text = "입력한 문장을 번역하고 있습니다...";
                var payload = JsonSerializer.Serialize(new { text = original, source = "ko", target = conversation.TargetLanguage, back_translate = false });
                using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var response = await Http.PostAsync("http://192.168.0.102:8000/translate", content);
                response.EnsureSuccessStatusCode();
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                translated = FindTranslation(document.RootElement);
                if (string.IsNullOrWhiteSpace(translated))
                {
                    ActivityText.Text = "번역 결과가 없어 전송하지 않았습니다. 원문은 입력창에 남아 있습니다.";
                    return;
                }
            }

            var outgoing = SendModeBox.SelectedIndex switch
            {
                0 => translated,
                1 => original + Environment.NewLine + translated,
                _ => original
            };

            input.SetFocus();
            valuePattern.SetValue(outgoing);
            await Task.Delay(250);
            keybd_event(0x0D, 0, 0, UIntPtr.Zero);
            await Task.Delay(100);
            keybd_event(0x0D, 0, 0x0002, UIntPtr.Zero);
            ActivityText.Text = "번역문을 카카오톡에 전송했습니다.";
        }
        catch (Exception ex)
        {
            ActivityText.Text = "번역·전송 실패: " + ex.Message;
        }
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

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    private struct NativeRect { public int Left, Top, Right, Bottom; }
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
