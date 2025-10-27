using Ordini.Processor;
using Ordini.Processor.Services;
using RabbitMQ.Client;
using Serilog;
using System.Reflection;

var builder = Host.CreateApplicationBuilder(args);

// --- Configurazione dei servizi ---
var configuration = builder.Configuration;

// Registra la connessione a RabbitMQ come singleton
builder.Services.AddSingleton(sp =>
{
    var factory = new ConnectionFactory()
    {
        HostName = configuration["RabbitMQ:HostName"],
        UserName = configuration["RabbitMQ:UserName"],
        Password = configuration["RabbitMQ:Password"],
        DispatchConsumersAsync = true
    };
    return factory.CreateConnection();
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

// Aggiunge il nostro servizio di logica di business per i pagamenti
builder.Services.AddScoped<OrdineService>();

// Aggiunge il worker come servizio ospitato
builder.Services.AddHostedService<Worker>();

// Registra l'OutboxPublisher come servizio in background
builder.Services.AddHostedService<OutboxPublisher>();  

var host = builder.Build();

// Avvia il worker con gestione delle eccezioni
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