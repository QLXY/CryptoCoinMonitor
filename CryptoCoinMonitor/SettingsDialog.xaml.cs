using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Windows;

namespace CryptoCoinMonitor
{
    public partial class SettingsDialog : Window
    {
        private AppConfig _config;
        private ApiSourceConfig _selectedApi;
        private bool _isEditing = false;

        public SettingsDialog(AppConfig config)
        {
            InitializeComponent();
            _config = config;
            LoadApiList();
        }

        private void LoadApiList()
        {
            ApiListBox.Items.Clear();
            foreach (var api in _config.ApiSources)
            {
                ApiListBox.Items.Add(api);
            }

            if (ApiListBox.Items.Count > 0)
            {
                ApiListBox.SelectedIndex = 0;
            }
        }

        private void ApiListBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_isEditing) return;

            _selectedApi = ApiListBox.SelectedItem as ApiSourceConfig;
            if (_selectedApi != null)
            {
                LoadSelectedApi(_selectedApi);
            }
        }

        private void LoadSelectedApi(ApiSourceConfig api)
        {
            _isEditing = true;
            NameTextBox.Text = api.Name;
            BtcUrlTextBox.Text = api.BtcUrl;
            EthUrlTextBox.Text = api.EthUrl;
            ApiTypeComboBox.Text = api.ApiType;
            EnabledCheckBox.IsChecked = api.Enabled;
            _isEditing = false;
        }

        private void SaveSelectedApi()
        {
            if (_selectedApi == null) return;

            _selectedApi.Name = NameTextBox.Text;
            _selectedApi.BtcUrl = BtcUrlTextBox.Text;
            _selectedApi.EthUrl = EthUrlTextBox.Text;
            _selectedApi.ApiType = (ApiTypeComboBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content.ToString() ?? "Simple";
            _selectedApi.Enabled = EnabledCheckBox.IsChecked ?? true;

            // 刷新列表显示
            int selectedIndex = ApiListBox.SelectedIndex;
            LoadApiList();
            ApiListBox.SelectedIndex = selectedIndex;
        }

        private void AddButton_Click(object sender, RoutedEventArgs e)
        {
            SaveSelectedApi();

            var newApi = new ApiSourceConfig
            {
                Name = "新API源",
                BtcUrl = "https://api.example.com/btc",
                EthUrl = "https://api.example.com/eth",
                ApiType = "Simple",
                Enabled = true
            };

            _config.ApiSources.Add(newApi);
            LoadApiList();
            ApiListBox.SelectedItem = newApi;
        }

        private void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedApi == null) return;

            var result = MessageBox.Show(
                $"确定要删除API源 \"{_selectedApi.Name}\" 吗？",
                "确认删除",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _config.ApiSources.Remove(_selectedApi);
                LoadApiList();

                if (ApiListBox.Items.Count > 0)
                {
                    ApiListBox.SelectedIndex = 0;
                }
                else
                {
                    ClearEditor();
                }
            }
        }

        private async void TestButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedApi == null)
            {
                MessageBox.Show("请先选择一个API源", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SaveSelectedApi();

            TestButton.IsEnabled = false;
            TestButton.Content = "测试中...";

            try
            {
                using (var client = new HttpClient())
                {
                    client.Timeout = System.TimeSpan.FromSeconds(10);
                    client.DefaultRequestHeaders.Add("User-Agent", "CryptoMonitor/1.0");

                    // 测试BTC URL
                    var btcResponse = await client.GetStringAsync(_selectedApi.BtcUrl);
                    bool btcSuccess = !string.IsNullOrEmpty(btcResponse) && btcResponse.Length > 10;

                    // 测试ETH URL
                    var ethResponse = await client.GetStringAsync(_selectedApi.EthUrl);
                    bool ethSuccess = !string.IsNullOrEmpty(ethResponse) && ethResponse.Length > 10;

                    string message = $"测试结果：\n\nBTC API: {(btcSuccess ? "✅ 成功" : "❌ 失败")}\nETH API: {(ethSuccess ? "✅ 成功" : "❌ 失败")}\n\n" +
                                   $"BTC响应(前100字符):\n{btcResponse.Substring(0, Math.Min(100, btcResponse.Length))}\n\n" +
                                   $"ETH响应(前100字符):\n{ethResponse.Substring(0, Math.Min(100, ethResponse.Length))}";

                    MessageBox.Show(message, "API测试结果", MessageBoxButton.OK,
                        btcSuccess && ethSuccess ? MessageBoxImage.Information : MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"测试失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                TestButton.IsEnabled = true;
                TestButton.Content = "🔍 测试选中";
            }
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                "确定要恢复默认API配置吗？这将丢失所有自定义设置。",
                "恢复默认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                _config.ApiSources = AppConfig.Load().ApiSources;
                LoadApiList();

                if (ApiListBox.Items.Count > 0)
                {
                    ApiListBox.SelectedIndex = 0;
                }
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            SaveSelectedApi();
            _config.Save();

            MessageBox.Show("配置已保存！", "保存成功", MessageBoxButton.OK, MessageBoxImage.Information);
            this.DialogResult = true;
            this.Close();
        }

        private void ClearEditor()
        {
            NameTextBox.Text = "";
            BtcUrlTextBox.Text = "";
            EthUrlTextBox.Text = "";
            ApiTypeComboBox.SelectedIndex = 0;
            EnabledCheckBox.IsChecked = true;
            _selectedApi = null;
        }
    }
}