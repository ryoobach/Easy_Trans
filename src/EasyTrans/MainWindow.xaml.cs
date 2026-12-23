using System.Diagnostics;
using System.Net.Http;
using System.Windows;
namespace EasyTrans;
public partial class MainWindow : Window
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };
    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await CheckTranslationServerAsync();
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
        var process = Process.GetProcessesByName("KakaoTalk").FirstOrDefault();
        if (process is null) { ActivityText.Text = "카카오톡 PC가 실행 중이 아닙니다. 실행 후 다시 연결해 주세요."; return; }
        KakaoConnectButton.Content = "카카오톡 실행 확인됨";
        ActivityText.Text = $"카카오톡이 감지되었습니다: {process.MainWindowTitle}\n다음 단계에서 대화방 감지와 메시지 읽기·보내기를 연결합니다.";
        if (!string.IsNullOrWhiteSpace(process.MainWindowTitle) && !ConversationBox.Items.Contains(process.MainWindowTitle)) ConversationBox.Items.Add(process.MainWindowTitle);
    }
}
