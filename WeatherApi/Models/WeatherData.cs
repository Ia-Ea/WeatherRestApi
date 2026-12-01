namespace WeatherApi.Models;

public class WeatherData
{
    // public string Id { get; set; } = string.Empty;
    public double? Temperatur { get; set; }
    public double? Niederschlag { get; set; }
    public double? Windgeschwindigkeit { get; set; }
    public DateTimeOffset MessZeitpunkt { get; set; }

}