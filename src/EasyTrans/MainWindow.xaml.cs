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
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace EasyTrans;

public partial class MainWindow : Window
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer _scanTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _languageRefreshTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private readonly string _appDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Easy_Trans");
    private readonly string _settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Easy_Trans", "conversations.json");
    private string LogFilePath => Path.Combine(_appDataFolder, "Logs", $"Easy_Trans_{DateTime.Now:yyyyMMdd}.log");
    private readonly ObservableCollection<ConversationSetting> _conversations = new();
    private readonly Dictionary<string, ConversationSetting> _saved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _seenLines = new(StringComparer.OrdinalIgnoreCase);
    private OcrEngine? _ocrEngine;
    private bool _scanning;
    private bool _facebookScanning;
    private bool _ocrBusy;
    private IntPtr _keyboardHook;
    private LowLevelKeyboardProc? _keyboardProc;
    private int _autoSendBusy;
    private volatile bool _sendingSyntheticEnter;

    public MainWindow()
    {
        InitializeComponent();
        ConversationGrid.ItemsSource = _conversations;
        ConversationGrid.Columns[2].SetValue(DataGridComboBoxColumn.ItemsSourceProperty, Languages.All);
        LoadSettings();
        _scanTimer.Tick += async (_, _) =>
        {
            if (_scanning) { ScanKakaoTalk(); await PollKakaoTalkMessagesAsync(); }
            if (_facebookScanning) { ScanFacebookMessenger(); await PollFacebookMessagesAsync(); }
        };
        Loaded += async (_, _) =>
        {
            LogEvent("INFO", "Easy Trans started");
            await CheckTranslationServerAsync();
            await RefreshLanguagesAsync();
            _languageRefreshTimer.Tick += async (_, _) => await RefreshLanguagesAsync();
            _languageRefreshTimer.Start();
            _ocrEngine = OcrEngine.TryCreateFromUserProfileLanguages();
            OcrStatusText.Text = _ocrEngine == null
                ? "Windows OCR 언어가 설치되지 않았습니다. 한국어 OCR 언어 팩을 확인해 주세요."
                : (_facebookScanning ? "Facebook Messenger 새 메시지 OCR 대기 중" : _scanning ? "카카오톡 새 메시지 OCR 대기 중" : "메신저 감지 대기 중");
        };
        Closed += (_, _) => { _scanTimer.Stop(); _languageRefreshTimer.Stop(); RemoveKeyboardHook(); SaveSettings(); };
    }

    private async Task CheckTranslationServerAsync()
    {
        try
        {
            using var response = await Http.GetAsync("http://192.168.0.102:8000/health");
            ServerStatusText.Text = response.IsSuccessStatusCode ? "번역 서버 연결됨" : "번역 서버 응답 오류";
        }
        catch (Exception ex) { ServerStatusText.Text = "번역 서버 연결 안 됨"; LogEvent("ERROR", "Translation server health check failed: " + ex.Message); }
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
            if (items.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in items.EnumerateObject())
                {
                    var code = property.Name;
                    var name = code switch
                    {
                        "ko" => "한국어", "en" => "영어", "th" => "태국어",
                        "vi" => "베트남어", "lo" => "라오스어", "ja" => "일본어",
                        "zh" => "중국어(간체)", "ru" => "러시아어", _ => code
                    };
                    refreshed.Add(new LanguageOption { Code = code, Name = name });
                }
            }
            else if (items.ValueKind == JsonValueKind.Array)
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
            KakaoConnectButton.Content = "카카오톡 자동번역 중지";
            InstallKeyboardHook();
            ScanKakaoTalk();
            _scanTimer.Start();
            ActivityText.Text = "자동 번역·전송 사용 중: 카카오톡 입력 후 Enter를 누르세요.";
            _ = PollKakaoTalkMessagesAsync();
        }
        else
        {
            if (!_facebookScanning) { _scanTimer.Stop(); RemoveKeyboardHook(); }
            KakaoConnectButton.Content = "카카오톡 자동번역 시작";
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

    private void FacebookConnect_Click(object sender, RoutedEventArgs e)
    {
        _facebookScanning = !_facebookScanning;
        if (_facebookScanning)
        {
            FacebookConnectButton.Content = "Facebook 감지 중지";
            InstallKeyboardHook();
            ScanFacebookMessenger();
            _scanTimer.Start();
            ActivityText.Text = "Chrome에서 Facebook Messenger 대화창을 열어 두세요. 새 외국어 메시지를 감지합니다.";
            _ = PollFacebookMessagesAsync();
        }
        else
        {
            if (!_scanning) { _scanTimer.Stop(); RemoveKeyboardHook(); }
            FacebookConnectButton.Content = "Facebook Messenger";
            ActivityText.Text = "Facebook Messenger 감지를 중지했습니다.";
        }
    }

    private void ScanFacebookMessenger()
    {
        var windows = GetFacebookMessengerWindows();

        foreach (var window in windows)
        {
            var title = window.Title;
            var key = "Facebook|" + title;
            if (_conversations.Any(c => c.Messenger == "Facebook" && c.Key == key)) continue;
            if (!_saved.TryGetValue(key, out var setting))
            {
                setting = new ConversationSetting { Messenger = "Facebook", Title = title, Key = key, TargetLanguage = "en" };
                _saved[key] = setting;
            }
            _conversations.Add(setting);
        }
        SaveSettings();
    }

    private async Task PollFacebookMessagesAsync()
    {
        if (_ocrBusy || _ocrEngine == null || !_facebookScanning) return;
        _ocrBusy = true;
        try
        {
            var windows = GetFacebookMessengerWindows();

            foreach (var window in windows)
            {
                var key = "Facebook|" + window.Title;
                var conversation = _conversations.FirstOrDefault(c => c.Key == key);
                if (conversation == null) continue;
                var lines = await ReadWindowTextAsync(window.Handle);
                if (lines.Count == 0) continue;
                if (!_seenLines.TryGetValue(key, out var seen))
                {
                    seen = new HashSet<string>(StringComparer.Ordinal);
                    _seenLines[key] = seen;
                    foreach (var line in lines) seen.Add(NormalizeLine(line));
                    OcrStatusText.Text = "Facebook Messenger 새 메시지 OCR 대기 중";
                    continue;
                }

                foreach (var line in lines)
                {
                    var normalized = NormalizeLine(line);
                    if (normalized.Length < 3 || !seen.Add(normalized)) continue;
                    if (seen.Count > 600) { seen.Clear(); seen.Add(normalized); }
                    if (ContainsKorean(normalized)) continue;
                    OcrStatusText.Text = "Facebook Messenger: 새 메시지 번역 중...";
                    var translated = await TranslateIncomingAsync(normalized);
                    if (!string.IsNullOrWhiteSpace(translated))
                    {
                        LatestTranslationText.Text = $"Facebook Messenger\n{normalized}\n↓\n{translated}";
                        OcrStatusText.Text = "Facebook 새 메시지 번역 완료";
                    }
                }
            }
        }
        catch (Exception ex)
        {
            OcrStatusText.Text = "Facebook OCR 오류: " + ex.Message;
            LogEvent("ERROR", "Facebook Messenger OCR error: " + ex);
        }
        finally { _ocrBusy = false; }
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
                    OcrStatusText.Text = "카카오톡 새 메시지 OCR 대기 중";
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
            LogEvent("ERROR", "KakaoTalk OCR error: " + ex);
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
        if (text.Any(c => c >= '\u0400' && c <= '\u04FF')) return "ru";
        if (text.Any(c => c >= '\u3040' && c <= '\u30FF')) return "ja";
        if (text.Any(c => c >= '\u4E00' && c <= '\u9FFF')) return "zh";
        if (text.Any(c => "ăâđêôơưĂÂĐÊÔƠƯ".Contains(c)) || text.Count(c => "áàảãạấầẩẫậắằẳẵặéèẻẽẹếềểệíìỉĩịóòỏõọốồổỗộớờởỡợúùủũụứừửữựýỳỹỵ".Contains(c)) > 1) return "vi";
        return "en";
    }

    private static bool ContainsKorean(string text) => text.Count(c => c >= '\uAC00' && c <= '\uD7A3') >= 2;
    private static string NormalizeLine(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    private void InstallKeyboardHook()
    {
        if (_keyboardHook != IntPtr.Zero) return;
        _keyboardProc = KeyboardHookCallback;
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule!;
        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, GetModuleHandle(module.ModuleName), 0);
        ActivityText.Text = _keyboardHook == IntPtr.Zero
            ? "키보드 자동 번역 연결 실패"
            : "자동 번역·전송 대기 중입니다. 카카오톡에서 Enter를 누르세요.";
    }

    private void RemoveKeyboardHook()
    {
        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
        _keyboardProc = null;
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_sendingSyntheticEnter &&
            (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
        {
            var key = Marshal.ReadInt32(lParam);
            if (key == VK_RETURN && GetAsyncKeyState(VK_SHIFT) >= 0 &&
                (_scanning || _facebookScanning) && Interlocked.CompareExchange(ref _autoSendBusy, 1, 0) == 0)
            {
                var foreground = GetForegroundWindow();
                if (IsKakaoTalkWindow(foreground))
                {
                    Dispatcher.BeginInvoke(new Action(async () => await AutoTranslateAndSendAsync(foreground)));
                    return (IntPtr)1;
                }
                if (_facebookScanning && IsFacebookMessengerWindow(foreground))
                {
                    Dispatcher.BeginInvoke(new Action(async () => await AutoTranslateAndSendFacebookAsync(foreground)));
                    return (IntPtr)1;
                }
                Interlocked.Exchange(ref _autoSendBusy, 0);
            }
        }
        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static bool IsKakaoTalkWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var processId);
        try { return Process.GetProcessById((int)processId).ProcessName.Equals("KakaoTalk", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static bool IsChromeWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out var processId);
        try { return Process.GetProcessById((int)processId).ProcessName.Equals("chrome", StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static bool IsFacebookMessengerTitle(string title)
    {
        return !string.IsNullOrWhiteSpace(title) &&
            (title.Contains("Facebook", StringComparison.OrdinalIgnoreCase) ||
             title.Contains("Messenger", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class MessengerWindow
    {
        public string Title { get; init; } = "";
        public IntPtr Handle { get; init; }
    }

    private static List<MessengerWindow> GetFacebookMessengerWindows()
    {
        var windows = new List<MessengerWindow>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || !IsChromeWindow(hwnd)) return true;
            var titleLength = GetWindowTextLength(hwnd);
            if (titleLength <= 0) return true;
            var titleBuffer = new StringBuilder(titleLength + 2);
            GetWindowText(hwnd, titleBuffer, titleBuffer.Capacity);
            var title = titleBuffer.ToString().Trim();
            if (IsFacebookMessengerTitle(title))
                windows.Add(new MessengerWindow { Title = title, Handle = hwnd });
            return true;
        }, IntPtr.Zero);
        return windows
            .GroupBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }

    private static bool IsFacebookMessengerWindow(IntPtr hwnd)
    {
        if (!IsChromeWindow(hwnd)) return false;
        var length = GetWindowTextLength(hwnd);
        if (length <= 0) return false;
        var title = new StringBuilder(length + 2);
        GetWindowText(hwnd, title, title.Capacity);
        return IsFacebookMessengerTitle(title.ToString());
    }

    private static void SendCtrlShortcut(byte key)
    {
        keybd_event(0x11, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, 0, UIntPtr.Zero);
        keybd_event(key, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(0x11, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static string CopySelectedComposerText()
    {
        Clipboard.Clear();
        SendCtrlShortcut(0x43); // Ctrl+C
        Thread.Sleep(120);
        return Clipboard.ContainsText(TextDataFormat.UnicodeText)
            ? Clipboard.GetText(TextDataFormat.UnicodeText)
            : "";
    }

    private async Task AutoTranslateAndSendFacebookAsync(IntPtr chromeWindow)
    {
        try
        {
            if (!IsChromeWindow(GetForegroundWindow())) return;
            GetWindowThreadProcessId(chromeWindow, out var processId);
            using var process = Process.GetProcessById((int)processId);
            var title = SafeTitle(process);
            var conversation = _conversations.FirstOrDefault(c =>
                c.Messenger == "Facebook" && c.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
            if (conversation == null)
            {
                ActivityText.Text = "Facebook 대화창을 목록에서 확인하지 못했습니다. 감지를 켠 뒤 다시 시도해 주세요.";
                return;
            }

            // Chrome Messenger often exposes its contenteditable composer without ValuePattern.
            // Accept only a focused editable/document element, then use clipboard shortcuts as fallback.
            AutomationElement? input = AutomationElement.FocusedElement;
            for (var depth = 0; input != null && depth < 10; depth++)
            {
                try
                {
                    var type = input.Current.ControlType;
                    if (type == ControlType.Edit || type == ControlType.Document)
                        break;
                    input = TreeWalker.ControlViewWalker.GetParent(input);
                }
                catch { input = null; }
            }

            if (input == null ||
                (input.Current.ControlType != ControlType.Edit && input.Current.ControlType != ControlType.Document))
            {
                ActivityText.Text = "Facebook 입력칸을 확인하지 못했습니다. 메신저 입력칸을 클릭한 뒤 Enter를 눌러 주세요.";
                LogEvent("WARN", "Facebook focused composer element was not found; send blocked.");
                return;
            }

            input.SetFocus();
            ValuePattern? valuePattern = null;
            try
            {
                if (input.TryGetCurrentPattern(ValuePattern.Pattern, out var valueObject) &&
                    !((ValuePattern)valueObject).Current.IsReadOnly)
                    valuePattern = (ValuePattern)valueObject;
            }
            catch { }

            string original = valuePattern != null
                ? valuePattern.Current.Value?.Trim() ?? ""
                : CopySelectedComposerText().Trim();

            if (string.IsNullOrWhiteSpace(original))
            {
                ActivityText.Text = "Facebook 입력 내용을 읽지 못했습니다. 입력칸을 다시 클릭하고 메시지를 입력해 주세요.";
                LogEvent("WARN", "Facebook composer text unavailable through ValuePattern or clipboard.");
                return;
            }

            ActivityText.Text = $"{conversation.Title}: Facebook 메시지 번역 중...";
            var translated = original;
            if (SendModeBox.SelectedIndex != 2)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    text = original,
                    source = "ko",
                    target = conversation.TargetLanguage,
                    back_translate = false
                });
                using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var response = await Http.PostAsync("http://192.168.0.102:8000/translate", content);
                response.EnsureSuccessStatusCode();
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                translated = FindTranslation(document.RootElement);
                if (string.IsNullOrWhiteSpace(translated))
                {
                    ActivityText.Text = "번역 결과가 없어 Facebook 전송을 차단했습니다. 원문은 입력칸에 남아 있습니다.";
                    return;
                }
            }

            var outgoing = SendModeBox.SelectedIndex switch
            {
                1 => original + Environment.NewLine + translated,
                2 => original,
                _ => translated
            };

            if (!IsChromeWindow(GetForegroundWindow()))
            {
                ActivityText.Text = "Chrome 창이 바뀌어 Facebook 전송을 보류했습니다.";
                return;
            }

            input.SetFocus();
            if (valuePattern != null)
            {
                valuePattern.SetValue(outgoing);
                await Task.Delay(180);
                if (!string.Equals(valuePattern.Current.Value, outgoing, StringComparison.Ordinal))
                {
                    ActivityText.Text = "Facebook 번역문 적용을 확인하지 못해 전송을 차단했습니다.";
                    LogEvent("ERROR", "Facebook composer ValuePattern rejected translated text.");
                    return;
                }
            }
            else
            {
                Clipboard.SetText(outgoing, TextDataFormat.UnicodeText);
                SendCtrlShortcut(0x41); // Ctrl+A in the focused composer
                SendCtrlShortcut(0x56); // Ctrl+V
                await Task.Delay(250);

                var applied = CopySelectedComposerText();
                if (!string.Equals(applied.Trim(), outgoing.Trim(), StringComparison.Ordinal))
                {
                    ActivityText.Text = "Facebook 입력칸에 번역문 적용을 확인하지 못해 전송을 차단했습니다.";
                    LogEvent("ERROR", "Facebook contenteditable composer did not accept clipboard paste.");
                    return;
                }
            }

            _sendingSyntheticEnter = true;
            keybd_event(VK_RETURN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_RETURN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            _sendingSyntheticEnter = false;
            ActivityText.Text = $"{conversation.Title}: Facebook 번역문 전송 완료";
            LogEvent("INFO", $"Facebook automatic message translated and sent to {title}");
        }
        catch (Exception ex)
        {
            _sendingSyntheticEnter = false;
            ActivityText.Text = "Facebook 번역·전송 오류 - 원문 전송은 차단했습니다.";
            LogEvent("ERROR", "Facebook automatic translate/send failed: " + ex);
        }
        finally
        {
            Interlocked.Exchange(ref _autoSendBusy, 0);
        }
    }

    private async Task AutoTranslateAndSendAsync(IntPtr kakaoWindow)
    {
        try
        {
            if (!IsKakaoTalkWindow(GetForegroundWindow())) return;
            GetWindowThreadProcessId(kakaoWindow, out var processId);
            using var process = Process.GetProcessById((int)processId);
            var title = SafeTitle(process);
            var conversation = _conversations.FirstOrDefault(c =>
                c.Messenger == "카카오톡" && c.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
            if (conversation == null)
            {
                ActivityText.Text = "대화방을 목록에 등록하는 중입니다. 잠시 후 다시 Enter를 눌러 주세요.";
                ScanKakaoTalk();
                return;
            }

            // KakaoTalk's message editor is often exposed as RICHEDIT50W without UIA ValuePattern.
            // Locate the actual native child control instead of relying only on UI Automation.
            var inputHandle = FindKakaoMessageInput(kakaoWindow);
            if (inputHandle == IntPtr.Zero)
            {
                ActivityText.Text = "카카오톡 메시지 입력칸을 찾지 못했습니다. 대화창 아래 입력란을 한 번 클릭한 뒤 다시 Enter를 눌러 주세요.";
                LogEvent("WARN", "KakaoTalk native message input control was not found.");
                return;
            }

            var original = ReadNativeControlText(inputHandle).Trim();
            if (string.IsNullOrWhiteSpace(original))
            {
                ActivityText.Text = "입력 내용이 없어 전송하지 않았습니다.";
                return;
            }

            ActivityText.Text = $"{conversation.Title}: 자동 번역 중...";
            var translated = original;
            if (SendModeBox.SelectedIndex != 2)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    text = original,
                    source = "ko",
                    target = conversation.TargetLanguage,
                    back_translate = false
                });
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
                1 => original + Environment.NewLine + translated,
                2 => original,
                _ => translated
            };
            if (!IsKakaoTalkWindow(GetForegroundWindow()))
            {
                ActivityText.Text = "카카오톡 창이 활성화되지 않아 전송을 보류했습니다.";
                return;
            }

            SetForegroundWindow(kakaoWindow);
            SetFocus(inputHandle);
            SendMessageText(inputHandle, WM_SETTEXT, IntPtr.Zero, outgoing);
            await Task.Delay(180);
            var written = ReadNativeControlText(inputHandle);
            if (!string.Equals(written, outgoing, StringComparison.Ordinal))
            {
                ActivityText.Text = "번역문을 입력칸에 적용하지 못했습니다. 원문은 전송하지 않았습니다.";
                LogEvent("ERROR", "KakaoTalk message editor did not accept WM_SETTEXT.");
                return;
            }

            SetFocus(inputHandle);
            _sendingSyntheticEnter = true;
            keybd_event(VK_RETURN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_RETURN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            _sendingSyntheticEnter = false;
            ActivityText.Text = $"{conversation.Title}: 번역문 자동 전송 완료";
            LogEvent("INFO", $"Automatic message translated and sent to {title}");
        }
        catch (Exception ex)
        {
            _sendingSyntheticEnter = false;
            ActivityText.Text = "자동 번역·전송 오류: " + ex.Message;
            LogEvent("ERROR", "Automatic translate/send failed: " + ex);
        }
        finally
        {
            Interlocked.Exchange(ref _autoSendBusy, 0);
        }
    }

    private static IntPtr FindKakaoMessageInput(IntPtr window)
    {
        IntPtr best = IntPtr.Zero;
        var bestBottom = int.MinValue;
        EnumChildWindows(window, (child, _) =>
        {
            if (!IsWindowVisible(child) || !IsWindowEnabled(child)) return true;
            var className = new StringBuilder(128);
            GetClassName(child, className, className.Capacity);
            var name = className.ToString();
            if (!name.Contains("RICHEDIT", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("EDIT", StringComparison.OrdinalIgnoreCase)) return true;
            if (!GetWindowRect(child, out var rect)) return true;
            var height = rect.Bottom - rect.Top;
            if (height < 18 || rect.Bottom <= bestBottom) return true;
            best = child;
            bestBottom = rect.Bottom;
            return true;
        }, IntPtr.Zero);
        return best;
    }

    private static string ReadNativeControlText(IntPtr control)
    {
        var length = (int)SendMessage(control, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
        var buffer = new StringBuilder(Math.Clamp(length + 2, 256, 32768));
        SendMessageText(control, WM_GETTEXT, (IntPtr)buffer.Capacity, buffer);
        return buffer.ToString();
    }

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
            LogEvent("ERROR", "Manual translate/send failed: " + ex);
        }
    }

    private void LogEvent(string level, string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFilePath)!);
            var safeMessage = message.Replace("\r", " ").Replace("\n", " ");
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {safeMessage}";
            File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
        }
        catch { }
    }

    private async void SendLogs_Click(object sender, RoutedEventArgs e)
    {
        SendLogsButton.IsEnabled = false;
        LogEvent("INFO", "User requested log upload");
        try
        {
            var folder = Path.GetDirectoryName(LogFilePath)!;
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "Easy_Trans_*.log").OrderBy(p => p).ToArray() : Array.Empty<string>();
            if (files.Length == 0) { LogSendStatusText.Text = "전송할 로그가 없습니다."; return; }
            var version = typeof(MainWindow).Assembly.GetName().Version?.ToString() ?? "unknown";
            var sent = 0;
            foreach (var file in files)
            foreach (var line in await File.ReadAllLinesAsync(file, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var level = line.Contains("[ERROR]") ? "ERROR" : line.Contains("[WARN]") ? "WARN" : "INFO";
                var payload = JsonSerializer.Serialize(new { app = "Easy Trans", version, level, message = line });
                using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var response = await Http.PostAsync("http://192.168.0.102:8787/api/v1/logs", content);
                response.EnsureSuccessStatusCode();
                sent++;
            }
            LogSendStatusText.Text = $"로그 {sent}건 전송 완료";
            LogEvent("INFO", $"Log upload completed: {sent} entries");
        }
        catch (Exception ex)
        {
            LogSendStatusText.Text = "로그 전송 실패 - 로그는 PC에 보관됩니다.";
            LogEvent("ERROR", "Log upload failed: " + ex);
        }
        finally { SendLogsButton.IsEnabled = true; }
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

    private const uint WM_GETTEXT = 0x000D;
    private const uint WM_GETTEXTLENGTH = 0x000E;
    private const uint WM_SETTEXT = 0x000C;

    private delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumChildProc callback, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumChildProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageText(IntPtr hwnd, uint message, IntPtr wParam, StringBuilder lParam);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageText(IntPtr hwnd, uint message, IntPtr wParam, string lParam);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int VK_RETURN = 0x0D;
    private const int VK_SHIFT = 0x10;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, IntPtr module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? moduleName);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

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
        new() { Code = "ko", Name = "한국어" },
        new() { Code = "en", Name = "영어" },
        new() { Code = "lo", Name = "라오스어" },
        new() { Code = "th", Name = "태국어" },
        new() { Code = "vi", Name = "베트남어" },
        new() { Code = "ja", Name = "일본어" },
        new() { Code = "zh", Name = "중국어(간체)" },
        new() { Code = "ru", Name = "러시아어" }
    };
}