using Microsoft.EntityFrameworkCore;
using NSwag.AspNetCore;

using WeatherApi.Data;
using WeatherApi.Services;


public partial class Program
{
    private static readonly object _lock = new object();
    private const int MaxRequestsPerMinute = 10;
    private static int requestCount = 0;
    private static DateTime windowStart = DateTime.UtcNow;

    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        
        builder.Services.AddHttpClient();
        builder.Services.AddControllers();
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<DwdWeatherService>();
        builder.Services.AddDbContext<DBWeather>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")).LogTo(Console.WriteLine, LogLevel.Information));
        builder.Services.AddHostedService<DwdBackgroundWorker>(); // Aktiviert den Worker
        // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddOpenApiDocument(config =>
        {
            config.DocumentName = "v1";
            config.Title = "TodoApi";
            config.Version = "v1";
            config.Description = "API-Dokumentation erstellt mit NSwag";
        });

        var app = builder.Build();
        
        app.Use(async (context, next) =>
        {
            bool isBlocked = MaxRateLimit();

            if (isBlocked)
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await context.Response.WriteAsync("Zu viele Anfragen. Bitte später versuchen.");
                return; 
            }

            await next.Invoke();
        });
        
        if (app.Environment.IsDevelopment()) // Configure the HTTP request pipeline.
        {
            app.UseOpenApi(); // 1. Generiert das JSON-Dokument
            app.UseSwaggerUi(config =>      // 2. Aktiviert die Swagger UI
            {
                config.DocumentTitle = "TodoApi - Swagger UI";
                config.Path = "/swagger";  // Die URL im Browser (https://localhost:XXXX/swagger)
            });
        }

        app.UseHttpsRedirection();
        app.UseAuthorization();
        app.MapControllers();
        app.Run();
    }

    public static bool MaxRateLimit()
    {
        lock (_lock) // Verhindert, dass zwei Threads gleichzeitig diesen Block betreten (Thread-Sicherheit)
        {
            if ((DateTime.UtcNow - windowStart).TotalMinutes >= 1)
            {
                windowStart = DateTime.UtcNow;
                requestCount = 0;
            }

            if (requestCount >= MaxRequestsPerMinute)
            {
                return true; // JA, es ist blockiert!
            }

            requestCount++;
            return false; // NEIN, nicht blockiert, Anforderung erlaubt
        }    

        // var request = new RestRequest(resource, Method.Get);
        // var response = await client.ExecuteAsync(request);

        // if (response.IsSuccessful)
        // {
        //     Console.WriteLine($"Antwort: {response.Content.Substring(0, Math.Min(response.Content.Length, 80))}...");
        // }
        // else
        // {
        //     Console.WriteLine($"Fehler: {response.StatusCode}");
        // }
    }
}