using System.ComponentModel.DataAnnotations.Schema;

public class DwdStation
{
    [Column("id")]    
    public long id {get; set;}

    [Column("stationid")]
    public string stationid { get; set; } = string.Empty; // Primärschlüssel (z.B. die Stations-ID vom DWD)

    [Column("name")]
    public string name { get; set; } = string.Empty;

    [Column("latitude")]    
    public double latitude { get; set; }  // Breitengrad

    [Column("longitude")]
    public double longitude { get; set; } // Längengrad

    [Column("stationtype")]
    public string stationtype { get; set; } = string.Empty; // z.B. Temperature, Wind, Precipitation
}