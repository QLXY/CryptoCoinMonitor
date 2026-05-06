using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CryptoCoinMonitor
{
    public partial class DataViewerDialog : Window
    {
        private readonly DataManager _dataManager;
        private Dictionary<string, List<PriceRecord>> _currentMonthData;

        public DataViewerDialog(DataManager dataManager)
        {
            InitializeComponent();
            _dataManager = dataManager;
            LoadAvailableMonths();
        }

        private void LoadAvailableMonths()
        {
            MonthComboBox.Items.Clear();
            var months = _dataManager.GetAvailableMonths();

            foreach (var month in months)
            {
                MonthComboBox.Items.Add(month);
            }

            if (MonthComboBox.Items.Count > 0)
            {
                MonthComboBox.SelectedIndex = MonthComboBox.Items.Count - 1; // 选择最新的月份
            }
            else
            {
                MessageBox.Show("暂无历史数据", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void MonthComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadData();
        }

        private void CoinComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadData();
        }

        private void LoadData()
        {
            if (MonthComboBox.SelectedItem == null) return;

            string selectedMonth = MonthComboBox.SelectedItem.ToString();
            string[] parts = selectedMonth.Split('/');

            if (parts.Length == 2 && int.TryParse(parts[0], out int year) && int.TryParse(parts[1], out int month))
            {
                _currentMonthData = _dataManager.GetMonthRecords(year, month);
                DisplayData();
            }
        }

        private void DisplayData()
        {
            if (_currentMonthData == null) return;

            string selectedCoin = (CoinComboBox.SelectedItem as ComboBoxItem)?.Content.ToString() ?? "BTC";

            if (_currentMonthData.ContainsKey(selectedCoin))
            {
                var records = _currentMonthData[selectedCoin];
                DataGrid.ItemsSource = records;

                // 更新统计信息
                UpdateStatistics(records);
            }
            else
            {
                DataGrid.ItemsSource = null;
                RecordCountText.Text = "0";
                HighPriceText.Text = "--";
                LowPriceText.Text = "--";
                AvgPriceText.Text = "--";
            }
        }

        private void UpdateStatistics(List<PriceRecord> records)
        {
            RecordCountText.Text = records.Count.ToString();

            var validPrices = records.Where(r => r.Price.HasValue && r.Price > 0).Select(r => r.Price.Value).ToList();

            if (validPrices.Count > 0)
            {
                HighPriceText.Text = $"$ {validPrices.Max():N2}";
                LowPriceText.Text = $"$ {validPrices.Min():N2}";
                AvgPriceText.Text = $"$ {validPrices.Average():N2}";
            }
            else
            {
                HighPriceText.Text = "--";
                LowPriceText.Text = "--";
                AvgPriceText.Text = "--";
            }
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = _dataManager.GetBaseDataPath();
                if (Directory.Exists(path))
                {
                    Process.Start("explorer.exe", path);
                }
                else
                {
                    MessageBox.Show("数据文件夹不存在", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开文件夹失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentMonthData == null || MonthComboBox.SelectedItem == null)
            {
                MessageBox.Show("请先选择月份", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var saveFileDialog = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = $"CryptoSummary_{MonthComboBox.SelectedItem.ToString().Replace("/", "_")}.csv",
                    DefaultExt = ".csv",
                    Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*"
                };

                if (saveFileDialog.ShowDialog() == true)
                {
                    await System.Threading.Tasks.Task.Run(() => ExportSummary(saveFileDialog.FileName));
                    MessageBox.Show("导出成功！", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportSummary(string filePath)
        {
            using (var writer = new StreamWriter(filePath, false, System.Text.Encoding.UTF8))
            {
                writer.WriteLine("币种,日期,开盘价,收盘价,最高价,最低价,平均价,记录数");

                foreach (var coinData in _currentMonthData)
                {
                    string coinType = coinData.Key;
                    var records = coinData.Value;

                    if (records.Count == 0) continue;

                    // 按天分组
                    var dailyGroups = records
                        .Where(r => r.Price.HasValue && r.Price > 0)
                        .GroupBy(r => r.Timestamp.Date)
                        .OrderBy(g => g.Key);

                    foreach (var dayGroup in dailyGroups)
                    {
                        var dayRecords = dayGroup.OrderBy(r => r.Timestamp).ToList();

                        var openPrice = dayRecords.First().Price;
                        var closePrice = dayRecords.Last().Price;
                        var highPrice = dayRecords.Max(r => r.Price);
                        var lowPrice = dayRecords.Min(r => r.Price);
                        var avgPrice = dayRecords.Average(r => r.Price);
                        var count = dayRecords.Count;

                        writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "{0},{1:yyyy-MM-dd},{2:F2},{3:F2},{4:F2},{5:F2},{6:F2},{7}",
                            coinType,
                            dayGroup.Key,
                            openPrice,
                            closePrice,
                            highPrice,
                            lowPrice,
                            avgPrice,
                            count
                        ));
                    }
                }
            }
        }
    }
}