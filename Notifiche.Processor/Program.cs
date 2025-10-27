using Microsoft.AspNetCore.SignalR.Client;
using Notifiche.Processor;
using RabbitMQ.Client;
using Serilog;
using System.Reflection;

var builder = Host.CreateApplicationBuilder(args);

// --- Aggiungi i servizi al container ---
var configuration = builder.Configuration;

// --- Configurazione di RabbitMQ ---
// Registra la connessione singleton a RabbitMQ.
builder.Services.AddSingleton(sp =>
{
    // Legge la configurazione "RabbitMQ" dal file appsettings.json
    var rabbitConfig = configuration.GetSection("RabbitMQ");

    // Crea la factory di connessione con i parametri configurati
    var factory = new ConnectionFactory()
    {
        HostName = rabbitConfig["HostName"],
        UserName = rabbitConfig["UserName"],
        Password = rabbitConfig["Password"],
        Port = int.TryParse(rabbitConfig["Port"], out var port) ? port : 5672,
        VirtualHost = rabbitConfig["VirtualHost"] ?? "/",
        DispatchConsumersAsync = true // Importante per i consumer asincroni
    };

    return factory.CreateConnection();
});

// --- Configurazione del Client SignalR ---
// Registra una connessione singleton all'Hub della tua API.
// Il worker manterrà questa connessione attiva per inviare le notifiche.
builder.Services.AddSingleton<HubConnection>(sp =>
{
    // Legge l'URL dell'Hub SignalR dalla configurazione
    var hubUrl = configuration["SignalR:HubUrl"]
        ?? throw new InvalidOperationException("URL dell'Hub SignalR non configurato.");

    // Crea la connessione all'Hub
    var connection = new HubConnectionBuilder()
        .WithUrl(hubUrl)
        .WithAutomaticReconnect() // Tenta di riconnettersi automaticamente se la connessione cade
        .Build();

    return connection;
});

// Ottiene il nome dell'applicazione per i log
var appName = Assembly.GetEntryAssembly()?.GetName().Name ?? "Worker";

// Configura Serilog
builder.Logging.ClearProviders();

//Read appsettings.json
Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.WithProperty("Application", appName) // Aggiunge il nome dell'applicazione ai log
    .CreateLogger();

// add the provider
builder.Logging.AddSerilog();

// Registra il Worker come servizio in background
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

try
{
    // Aggiungi il nuovo messaggio specifico prima di host.Run()
    Log.Information("Worker [{Application}] avviato con successo", Assembly.GetEntryAssembly()?.GetName().Name);

    host.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Il worker service è terminato in modo imprevisto.");
}
finally
{
    Log.CloseAndFlush();
}