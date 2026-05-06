using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace CryptoCoinMonitor
{
    public class AppConfig
    {
        public List<ApiSourceConfig> ApiSources { get; set; } = new List<ApiSourceConfig>();
        public int DefaultApiIndex { get; set; } = 0;
        public int UpdateInterval { get; set; } = 1; // 秒
        public bool AutoStart { get; set; } = true;
        public string Theme { get; set; } = "Dark";

        private static readonly string ConfigPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string json = File.ReadAllText(ConfigPath);
                    var config = JsonSerializer.Deserialize<AppConfig>(json);
                    if (config != null)
                    {
                        // 验证配置
                        if (config.ApiSources == null || config.ApiSources.Count == 0)
                        {
                            config.ApiSources = GetDefaultApiSources();
                        }
                        return config;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"配置文件加载失败，使用默认配置。\n{ex.Message}",
                    "配置加载", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            // 返回默认配置
            var defaultConfig = new AppConfig
            {
                ApiSources = GetDefaultApiSources()
            };
            defaultConfig.Save();
            return defaultConfig;
        }

        public void Save()
        {
            try
            {
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true
                };
                string json = JsonSerializer.Serialize(this, options);
                File.WriteAllText(ConfigPath, json);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"配置文件保存失败。\n{ex.Message}",
                    "配置保存", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static List<ApiSourceConfig> GetDefaultApiSources()
        {
            return new List<ApiSourceConfig>
            {
                new ApiSourceConfig
                {
                    Name = "Binance 价格API",
                    BtcUrl = "https://api.binance.com/api/v3/ticker/price?symbol=BTCUSDT",
                    EthUrl = "https://api.binance.com/api/v3/ticker/price?symbol=ETHUSDT",
                    ApiType = "Simple",
                    Enabled = true
                },
                new ApiSourceConfig
                {
                    Name = "CoinGecko API",
                    BtcUrl = "https://api.coingecko.com/api/v3/simple/price?ids=bitcoin&vs_currencies=usd",
                    EthUrl = "https://api.coingecko.com/api/v3/simple/price?ids=ethereum&vs_currencies=usd",
                    ApiType = "CoinGecko",
                    Enabled = true
                },
                new ApiSourceConfig
                {
                    Name = "Huobi API",
                    BtcUrl = "https://api.huobi.pro/market/detail/merged?symbol=btcusdt",
                    EthUrl = "https://api.huobi.pro/market/detail/merged?symbol=ethusdt",
                    ApiType = "Huobi",
                    Enabled = true
                },
                new ApiSourceConfig
                {
                    Name = "Binance 24小时API",
                    BtcUrl = "https://api.binance.com/api/v3/ticker/24hr?symbol=BTCUSDT",
                    EthUrl = "https://api.binance.com/api/v3/ticker/24hr?symbol=ETHUSDT",
                    ApiType = "Detailed",
                    Enabled = false
                }
            };
        }
    }

    public class ApiSourceConfig
    {
        public string Name { get; set; } = "New API";
        public string BtcUrl { get; set; } = "";
        public string EthUrl { get; set; } = "";
        public string ApiType { get; set; } = "Simple";
        public bool Enabled { get; set; } = true;

        public override string ToString()
        {
            return $"{Name} [{(Enabled ? "启用" : "禁用")}]";
        }
    }
}