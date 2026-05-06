using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace CryptoCoinMonitor
{

    public partial class MainWindow : Window
    {
        private readonly HttpClient _httpClient;
        private AppConfig _config;
        private bool _isMonitoring = false;
        private int _currentApiIndex = 0;
        private int _consecutiveErrors = 0;
        private PriceData _lastPrices = new PriceData();
        private DispatcherTimer _timer;
        private DataManager _dataManager;

        // 价格数据类
        public class PriceData
        {
            public double? BtcPrice { get; set; }
            public double? EthPrice { get; set; }
            public double? BtcHigh24h { get; set; }
            public double? BtcLow24h { get; set; }
            public double? EthHigh24h { get; set; }
            public double? EthLow24h { get; set; }
            public double? BtcChange24h { get; set; }
            public double? EthChange24h { get; set; }
            public double? LastBtcPrice { get; set; }
            public double? LastEthPrice { get; set; }
        }

        public MainWindow()
        {
            InitializeComponent();

            // 初始化数据管理器
            _dataManager = new DataManager();

            // 窗口关闭时保存缓冲数据
            this.Closing += (s, e) =>
            {
                _dataManager?.FlushBuffer();
            };

            // 定时刷新缓冲
            var flushTimer = new DispatcherTimer();
            flushTimer.Interval = TimeSpan.FromSeconds(30);
            flushTimer.Tick += (s, e) =>
            {
                _dataManager?.FlushBuffer();
            };
            flushTimer.Start();

            // 加载配置
            _config = AppConfig.Load();

            // 配置HttpClient
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.None
            };

            _httpClient = new HttpClient(handler);
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
            _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");
            _httpClient.Timeout = TimeSpan.FromSeconds(15);

            // 使用DispatcherTimer
            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(_config.UpdateInterval);
            _timer.Tick += Timer_Tick;

            // 订阅窗口加载事件
            this.Loaded += Window_Loaded;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_config.AutoStart)
            {
                await StartMonitoring();
            }
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            if (!_isMonitoring) return;

            try
            {
                var prices = await FetchPricesWithRetry();
                if (prices != null)
                {
                    await Dispatcher.InvokeAsync(() => UpdateDisplay(prices));
                    _consecutiveErrors = 0;
                    HideError();
                    UpdateCurrentApiDisplay();
                }
            }
            catch (Exception ex)
            {
                _consecutiveErrors++;

                System.Diagnostics.Debug.WriteLine($"错误 {_consecutiveErrors}: {ex.Message}");

                if (_consecutiveErrors >= 3)
                {
                    SwitchToNextEnabledApi();
                    _consecutiveErrors = 0;
                }

                await Dispatcher.InvokeAsync(() =>
                    ShowError($"连接失败 (尝试 {_consecutiveErrors}/3): {ex.Message}"));
            }
        }

        private async void StartButton_Click(object sender, RoutedEventArgs e)
        {
            await StartMonitoring();
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopMonitoring();
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            var settingsDialog = new SettingsDialog(_config);
            settingsDialog.Owner = this;

            if (settingsDialog.ShowDialog() == true)
            {
                ReloadConfiguration();
            }
        }

        private void ReloadConfigButton_Click(object sender, RoutedEventArgs e)
        {
            ReloadConfiguration();
        }

        // 添加数据查看按钮事件
        private void DataViewerButton_Click(object sender, RoutedEventArgs e)
        {
            // 先刷新缓冲区
            _dataManager.FlushBuffer();

            var viewerDialog = new DataViewerDialog(_dataManager);
            viewerDialog.Owner = this;
            viewerDialog.ShowDialog();
        }

        private void ReloadConfiguration()
        {
            bool wasMonitoring = _isMonitoring;
            StopMonitoring();

            _config = AppConfig.Load();
            _timer.Interval = TimeSpan.FromSeconds(_config.UpdateInterval);

            // 重置API索引
            _currentApiIndex = _config.DefaultApiIndex;
            _consecutiveErrors = 0;

            MessageBox.Show("配置已重新加载！", "配置更新",
                MessageBoxButton.OK, MessageBoxImage.Information);

            if (wasMonitoring)
            {
                _ = StartMonitoring();
            }
        }

        private async Task StartMonitoring()
        {
            if (_isMonitoring) return;

            _isMonitoring = true;

            StartButton.IsEnabled = false;
            StopButton.IsEnabled = true;

            UpdateStatus("正在连接...", Colors.Orange);

            // 立即获取一次数据
            try
            {
                var prices = await FetchPricesWithRetry();
                if (prices != null)
                {
                    UpdateDisplay(prices);
                    HideError();
                    UpdateCurrentApiDisplay();
                }
            }
            catch (Exception ex)
            {
                ShowError($"初始连接失败: {ex.Message}");
            }

            _timer.Start();
        }

        private void StopMonitoring()
        {
            _isMonitoring = false;
            _timer?.Stop();

            StartButton.IsEnabled = true;
            StopButton.IsEnabled = false;

            UpdateStatus("已停止", Colors.Gray);
        }

        private async Task<PriceData> FetchPricesWithRetry()
        {
            // 获取所有启用的API源
            var enabledApis = new List<ApiSourceConfig>();
            for (int i = 0; i < _config.ApiSources.Count; i++)
            {
                if (_config.ApiSources[i].Enabled)
                {
                    enabledApis.Add(_config.ApiSources[i]);
                }
            }

            if (enabledApis.Count == 0)
            {
                throw new Exception("没有启用的API源，请在设置中启用至少一个API源");
            }

            // 从当前索引开始尝试
            int startEnabledIndex = 0;
            for (int i = 0; i < enabledApis.Count; i++)
            {
                if (_config.ApiSources.IndexOf(enabledApis[i]) == _currentApiIndex)
                {
                    startEnabledIndex = i;
                    break;
                }
            }

            for (int i = 0; i < enabledApis.Count; i++)
            {
                int apiIndex = (startEnabledIndex + i) % enabledApis.Count;
                var apiSource = enabledApis[apiIndex];

                try
                {
                    var prices = await FetchPricesFromApi(apiSource);
                    if (prices != null && (prices.BtcPrice > 0 || prices.EthPrice > 0))
                    {
                        // 找到这个API在原始列表中的索引
                        _currentApiIndex = _config.ApiSources.IndexOf(apiSource);
                        return prices;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"API {apiSource.Name} 失败: {ex.Message}");
                    continue;
                }
            }

            throw new Exception("所有启用的API源均无法连接");
        }

        private async Task<PriceData> FetchPricesFromApi(ApiSourceConfig apiSource)
        {
            var prices = new PriceData();

            try
            {
                switch (apiSource.ApiType)
                {
                    case "CoinGecko":
                        // 获取BTC价格
                        var btcResponse = await _httpClient.GetStringAsync(apiSource.BtcUrl);
                        prices.BtcPrice = ExtractCoinGeckoPrice(btcResponse, "bitcoin", "usd");

                        // 获取ETH价格
                        var ethResponse = await _httpClient.GetStringAsync(apiSource.EthUrl);
                        prices.EthPrice = ExtractCoinGeckoPrice(ethResponse, "ethereum", "usd");
                        break;

                    case "Huobi":
                        // 获取BTC数据
                        var btcHuobiResponse = await _httpClient.GetStringAsync(apiSource.BtcUrl);
                        var btcHuobiData = ExtractHuobiData(btcHuobiResponse);
                        if (btcHuobiData != null)
                        {
                            prices.BtcPrice = btcHuobiData.Price;
                            prices.BtcHigh24h = btcHuobiData.High;
                            prices.BtcLow24h = btcHuobiData.Low;
                        }

                        // 获取ETH数据
                        var ethHuobiResponse = await _httpClient.GetStringAsync(apiSource.EthUrl);
                        var ethHuobiData = ExtractHuobiData(ethHuobiResponse);
                        if (ethHuobiData != null)
                        {
                            prices.EthPrice = ethHuobiData.Price;
                            prices.EthHigh24h = ethHuobiData.High;
                            prices.EthLow24h = ethHuobiData.Low;
                        }
                        break;

                    case "Detailed":
                        // 获取BTC详细数据
                        var btcDetailedResponse = await _httpClient.GetStringAsync(apiSource.BtcUrl);
                        prices.BtcPrice = ExtractJsonValue(btcDetailedResponse, "lastPrice");
                        prices.BtcHigh24h = ExtractJsonValue(btcDetailedResponse, "highPrice");
                        prices.BtcLow24h = ExtractJsonValue(btcDetailedResponse, "lowPrice");
                        prices.BtcChange24h = ExtractJsonValue(btcDetailedResponse, "priceChangePercent");

                        // 获取ETH详细数据
                        var ethDetailedResponse = await _httpClient.GetStringAsync(apiSource.EthUrl);
                        prices.EthPrice = ExtractJsonValue(ethDetailedResponse, "lastPrice");
                        prices.EthHigh24h = ExtractJsonValue(ethDetailedResponse, "highPrice");
                        prices.EthLow24h = ExtractJsonValue(ethDetailedResponse, "lowPrice");
                        prices.EthChange24h = ExtractJsonValue(ethDetailedResponse, "priceChangePercent");
                        break;

                    default: // Simple
                        // 获取BTC简单价格
                        var btcSimpleResponse = await _httpClient.GetStringAsync(apiSource.BtcUrl);
                        prices.BtcPrice = ExtractJsonValue(btcSimpleResponse, "price");

                        // 获取ETH简单价格
                        var ethSimpleResponse = await _httpClient.GetStringAsync(apiSource.EthUrl);
                        prices.EthPrice = ExtractJsonValue(ethSimpleResponse, "price");
                        break;
                }

                // 验证数据有效性
                if (prices.BtcPrice > 0 || prices.EthPrice > 0)
                {
                    // 保存上次价格用于计算变化
                    prices.LastBtcPrice = _lastPrices.BtcPrice;
                    prices.LastEthPrice = _lastPrices.EthPrice;

                    // 更新上次价格
                    if (prices.BtcPrice > 0)
                        _lastPrices.BtcPrice = prices.BtcPrice;
                    if (prices.EthPrice > 0)
                        _lastPrices.EthPrice = prices.EthPrice;

                    return prices;
                }
            }
            catch (HttpRequestException ex)
            {
                throw new Exception($"网络请求失败: {ex.Message}");
            }
            catch (Exception ex)
            {
                throw new Exception($"数据解析失败: {ex.Message}");
            }

            return null;
        }

        // JSON解析辅助方法
        private double? ExtractJsonValue(string json, string key)
        {
            try
            {
                string searchPattern = $"\"{key}\"";
                int startIndex = json.IndexOf(searchPattern);

                if (startIndex < 0) return null;

                startIndex += searchPattern.Length;

                // 跳过冒号和空格
                while (startIndex < json.Length && (json[startIndex] == ':' || json[startIndex] == ' '))
                    startIndex++;

                if (startIndex >= json.Length) return null;

                // 判断值是否被引号包围
                bool isQuoted = json[startIndex] == '"';
                if (isQuoted) startIndex++;

                // 查找值的结束位置
                int endIndex = startIndex;
                if (isQuoted)
                {
                    endIndex = json.IndexOf('"', startIndex);
                }
                else
                {
                    while (endIndex < json.Length &&
                           json[endIndex] != ',' &&
                           json[endIndex] != '}' &&
                           json[endIndex] != ']' &&
                           json[endIndex] != ' ')
                    {
                        endIndex++;
                    }
                }

                if (endIndex < 0) return null;

                // 提取值字符串
                string valueStr = json.Substring(startIndex, endIndex - startIndex);

                // 尝试解析为double
                if (double.TryParse(valueStr, NumberStyles.Any, CultureInfo.InvariantCulture, out double value))
                    return value;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"JSON解析错误: {ex.Message}");
            }

            return null;
        }

        private double? ExtractCoinGeckoPrice(string json, string coinName, string currency)
        {
            try
            {
                string searchPattern = $"\"{coinName}\":{{\"{currency}\":";
                int startIndex = json.IndexOf(searchPattern);
                if (startIndex >= 0)
                {
                    startIndex += searchPattern.Length;
                    int endIndex = json.IndexOf("}", startIndex);
                    if (endIndex >= 0)
                    {
                        string priceStr = json.Substring(startIndex, endIndex - startIndex);
                        if (double.TryParse(priceStr, NumberStyles.Any, CultureInfo.InvariantCulture, out double price))
                            return price;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CoinGecko解析错误: {ex.Message}");
            }
            return null;
        }

        private HuobiData ExtractHuobiData(string json)
        {
            var data = new HuobiData();

            try
            {
                // 提取tick数据
                int tickIndex = json.IndexOf("\"tick\":{");
                if (tickIndex >= 0)
                {
                    string tickJson = json.Substring(tickIndex + 7);
                    int braceCount = 0;
                    int tickEnd = 0;

                    for (int i = 0; i < tickJson.Length; i++)
                    {
                        if (tickJson[i] == '{') braceCount++;
                        else if (tickJson[i] == '}')
                        {
                            braceCount--;
                            if (braceCount == 0)
                            {
                                tickEnd = i;
                                break;
                            }
                        }
                    }

                    if (tickEnd > 0)
                    {
                        tickJson = tickJson.Substring(0, tickEnd + 1);

                        data.Price = ExtractJsonValue(tickJson, "close");
                        data.High = ExtractJsonValue(tickJson, "high");
                        data.Low = ExtractJsonValue(tickJson, "low");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Huobi解析错误: {ex.Message}");
            }

            return data;
        }

        private class HuobiData
        {
            public double? Price { get; set; }
            public double? High { get; set; }
            public double? Low { get; set; }
        }

        private void SwitchToNextEnabledApi()
        {
            // 获取启用的API列表
            var enabledApis = new List<ApiSourceConfig>();
            for (int i = 0; i < _config.ApiSources.Count; i++)
            {
                if (_config.ApiSources[i].Enabled)
                {
                    enabledApis.Add(_config.ApiSources[i]);
                }
            }

            if (enabledApis.Count > 0)
            {
                // 找到当前启用的索引
                int currentEnabledIndex = -1;
                for (int i = 0; i < enabledApis.Count; i++)
                {
                    if (_config.ApiSources.IndexOf(enabledApis[i]) == _currentApiIndex)
                    {
                        currentEnabledIndex = i;
                        break;
                    }
                }

                // 如果当前API不在启用列表中，从第一个开始
                if (currentEnabledIndex < 0)
                {
                    currentEnabledIndex = 0;
                }

                // 切换到下一个启用的API
                int nextEnabledIndex = (currentEnabledIndex + 1) % enabledApis.Count;
                _currentApiIndex = _config.ApiSources.IndexOf(enabledApis[nextEnabledIndex]);

                System.Diagnostics.Debug.WriteLine($"切换到API: {enabledApis[nextEnabledIndex].Name}");
            }
        }

        private void UpdateCurrentApiDisplay()
        {
            if (_currentApiIndex >= 0 && _currentApiIndex < _config.ApiSources.Count)
            {
                var currentApi = _config.ApiSources[_currentApiIndex];
                UpdateStatus($"已连接 ({currentApi.Name})", Colors.Green);
            }
        }

        private void UpdateDisplay(PriceData prices)
        {

            var now = DateTime.Now;

            // 更新BTC价格和数据记录
            if (prices.BtcPrice.HasValue && prices.BtcPrice > 0)
            {
                BtcPriceText.Text = FormatPrice(prices.BtcPrice.Value);

                // 记录BTC数据
                _dataManager.AddPriceRecord(new PriceRecord
                {
                    Timestamp = now,
                    CoinType = "BTC",
                    Price = prices.BtcPrice,
                    High24h = prices.BtcHigh24h,
                    Low24h = prices.BtcLow24h,
                    Change24h = prices.BtcChange24h
                });

                double? change = null;
                double? changePercent = null;

                if (prices.LastBtcPrice.HasValue && prices.LastBtcPrice > 0)
                {
                    change = prices.BtcPrice.Value - prices.LastBtcPrice.Value;
                    changePercent = (change.Value / prices.LastBtcPrice.Value) * 100;
                }

                BtcChangeText.Text = FormatChange(change, changePercent);
                BtcChangeText.Foreground = GetChangeColor(change ?? prices.BtcChange24h);

                if (prices.BtcHigh24h.HasValue)
                    BtcHighText.Text = FormatPrice(prices.BtcHigh24h.Value);
                if (prices.BtcLow24h.HasValue)
                    BtcLowText.Text = FormatPrice(prices.BtcLow24h.Value);
            }

            // 更新ETH价格和数据记录
            if (prices.EthPrice.HasValue && prices.EthPrice > 0)
            {
                EthPriceText.Text = FormatPrice(prices.EthPrice.Value);

                // 记录ETH数据
                _dataManager.AddPriceRecord(new PriceRecord
                {
                    Timestamp = now,
                    CoinType = "ETH",
                    Price = prices.EthPrice,
                    High24h = prices.EthHigh24h,
                    Low24h = prices.EthLow24h,
                    Change24h = prices.EthChange24h
                });

                double? change = null;
                double? changePercent = null;

                if (prices.LastEthPrice.HasValue && prices.LastEthPrice > 0)
                {
                    change = prices.EthPrice.Value - prices.LastEthPrice.Value;
                    changePercent = (change.Value / prices.LastEthPrice.Value) * 100;
                }

                EthChangeText.Text = FormatChange(change, changePercent);
                EthChangeText.Foreground = GetChangeColor(change ?? prices.EthChange24h);

                if (prices.EthHigh24h.HasValue)
                    EthHighText.Text = FormatPrice(prices.EthHigh24h.Value);
                if (prices.EthLow24h.HasValue)
                    EthLowText.Text = FormatPrice(prices.EthLow24h.Value);
            }


            LastUpdateText.Text = DateTime.Now.ToString("HH:mm:ss");
        }

        private string FormatPrice(double price)
        {
            if (price >= 1000)
                return $"$ {price:N2}";
            else if (price >= 1)
                return $"$ {price:N4}";
            else
                return $"$ {price:N6}";
        }

        private string FormatChange(double? change, double? changePercent)
        {
            if (change.HasValue && changePercent.HasValue && Math.Abs(change.Value) > 0.0001)
            {
                string arrow = change >= 0 ? "▲" : "▼";
                return $"{arrow} ${Math.Abs(change.Value):F2} ({changePercent.Value:F2}%)";
            }
            return "→ $0.00 (0.00%)";
        }

        private SolidColorBrush GetChangeColor(double? change)
        {
            if (!change.HasValue || Math.Abs(change.Value) < 0.0001)
                return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFA0A0A0"));

            return change >= 0
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF28A745"))
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFDC3545"));
        }

        private void UpdateStatus(string message, Color color)
        {
            StatusText.Text = message;
            StatusDot.Fill = new SolidColorBrush(color);

            if (color == Colors.Green && _isMonitoring)
            {
                var animation = new DoubleAnimation
                {
                    From = 1.0,
                    To = 0.5,
                    Duration = TimeSpan.FromSeconds(1),
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever
                };
                StatusDot.BeginAnimation(OpacityProperty, animation);
            }
            else
            {
                StatusDot.BeginAnimation(OpacityProperty, null);
                StatusDot.Opacity = 1.0;
            }
        }

        private void ShowError(string message)
        {
            ErrorMessageText.Text = message;
            ErrorBorder.Visibility = Visibility.Visible;
        }

        private void HideError()
        {
            ErrorBorder.Visibility = Visibility.Collapsed;
        }

        protected override void OnClosed(EventArgs e)
        {
            StopMonitoring();
            _httpClient?.Dispose();
            _timer?.Stop();
            base.OnClosed(e);
        }
    }
}