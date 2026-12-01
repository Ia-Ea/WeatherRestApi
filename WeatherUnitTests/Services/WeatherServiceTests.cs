using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using WeatherApi.Data;
using WeatherApi.Services;
using WeatherApi.Controllers;
using Xunit;

public class WeatherServiceTests 
{
    IHttpClientFactory _httpClientFactory;

    public WeatherServiceTests(IHttpClientFactory httpClient)
    {
        _httpClientFactory = httpClient;
    }
    private DBWeather GetInMemoryDbContext()
    {
        var options = new DbContextOptionsBuilder<DBWeather>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()) // Frische DB für jeden Test
            .Options;

        DBWeather context = new DBWeather(options);
        context.Database.EnsureCreated();
        return context;
    }

    [Fact]
    public async Task GetWeatherDataAsync()
    {
        // Arrange (Vorbereitung)
        using DBWeather? context = GetInMemoryDbContext();
        
        // Test-Daten in die In-Memory-Datenbank legen
        context.DwdStations.Add(new DwdStation 
        { 
            stationid = "01001", 
            name = "Test Station Münster", 
            latitude = 51.95, 
            longitude = 7.02 
        });
        await context.SaveChangesAsync();

        MemoryCache memoryCache = new MemoryCache(new MemoryCacheOptions());
        DwdWeatherService service = new DwdWeatherService(_httpClientFactory, memoryCache, context);
        WeatherController weather = new WeatherController(service, context);

        // Act (Ausführung)
        var result = await weather.GetWeatherDataAsync(51.95, 7.02, DateTime.Now.AddHours(-1), DateTime.Now);

        // Assert (Überprüfung)
        Assert.NotNull(result);
        var weatherData = result.ToList();
        Assert.Single(weatherData);
        Assert.Equal("Test Station Münster", weatherData[0].Name);
    }

    [Fact]
    public async Task GetWeatherDataAsync_ReturnsDataFromCache_OnSecondCall()
    {
        // Arrange
        using DBWeather? context = GetInMemoryDbContext();
        context.DwdStations.Add(new DwdStation 
        { 
            stationid = "02002", 
            name = "Gronau Station", 
            latitude = 52.21, 
            longitude = 7.03 
        });
        await context.SaveChangesAsync();

        MemoryCache memoryCache = new MemoryCache(new MemoryCacheOptions());
        DwdWeatherService service = new DwdWeatherService(_httpClientFactory, memoryCache, context);
        WeatherController weather = new WeatherController(service, context);

    
        // Erster Aufruf: Holt die Daten aus der DB und legt sie in den Cache
        var firstCall = await weather.GetWeatherDataAsync(52.21, 7.03, DateTime.Now.AddHours(-1), DateTime.Now);

        // Wir löschen die Station aus der DB – wenn sie jetzt zurückkommt, MUSS sie aus dem Cache kommen!
        context.DwdStations.Remove(context.DwdStations.First());
        await context.SaveChangesAsync();

        // Act
        var secondCall = await weather.GetWeatherDataAsync(52.21, 7.03, DateTime.Now.AddHours(-1), DateTime.Now);

        // Assert
        Assert.NotNull(secondCall);
        var weatherData = secondCall.ToList();
        Assert.Single(weatherData);
        Assert.Equal("Gronau Station", weatherData[0].Name);
    }
}