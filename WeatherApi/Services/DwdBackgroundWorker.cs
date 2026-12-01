using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace WeatherApi.Services
{
    public class DwdBackgroundWorker : BackgroundService
    {
        private readonly ILogger<DwdBackgroundWorker> _logger;
        private readonly IServiceProvider _serviceProvider; // Wichtig, um Scoped Services (wie DbContext) im Singleton-Worker zu nutzen 
        public static readonly Dictionary<string, bool> ActiveCacheKeys = new();
        
        public DwdBackgroundWorker(ILogger<DwdBackgroundWorker> logger, IServiceProvider serviceProvider)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("WeatherCacheWorker gestartet.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using (IServiceScope scope = _serviceProvider.CreateScope())
                    {
                        DwdWeatherService dwdweatherService = scope.ServiceProvider.GetRequiredService<DwdWeatherService>();
                        IMemoryCache _memoryCache = scope.ServiceProvider.GetRequiredService<IMemoryCache>();
                        
                        foreach (string? cacheKey in ActiveCacheKeys.Keys)
                        {
                       
                            if (_memoryCache.TryGetValue(cacheKey, out CachedWeatherData? cachedData))
                            {
                                (string stationId, string catagorie) = ExtractStationIdFromKey(cacheKey);

                                CachedWeatherData? freshData = await dwdweatherService.GetDataFromDwdAsync(
                                    stationId,
                                    catagorie,
                                    stoppingToken);

                                if (freshData != null)
                                {
                                    // 4. Dein geniales Prinzip: Messzeit vergleichen!
                                    if (freshData.MeasurementTimestamp > cachedData!.MeasurementTimestamp)
                                    {
                                        _memoryCache.Set(cacheKey, freshData);
                                        _logger.LogInformation($"Station {stationId}: Neuerer Messwert gefunden ({freshData.MeasurementTimestamp}), Cache aktualisiert.");
                                    }
                                    else
                                    {
                                        _logger.LogDebug($"Station {stationId}: Keine neueren Daten auf dem DWD-Server.");
                                    }
                                }
                            }
                        }
                    }
                }
                catch (TaskCanceledException)
                {
                    // Worker wird beendet
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Fehler beim Aktualisieren des Caches");
                }
                await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
            }

            _logger.LogInformation("WeatherCacheWorker gestoppt.");
        }

        

        private (string, string) ExtractStationIdFromKey(string key)
        {
            try
            {
                // Schneidet die ID aus dem Key (z.B. "weather_temp_01048" -> 01048)
                string[] parts = key.Split('_');
                string catagorie = parts.First();
                string id = parts.Last();
                return (id, catagorie);
            }
            catch(Exception ex)
            {
                Console.WriteLine(ex.Message);
                return("", "");
            }
        }
    }

}