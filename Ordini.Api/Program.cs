using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Ordini.Api.Configurations.JwtConfig;
using Ordini.Api.Configurations.SerilogConfig;
using Ordini.Api.Exceptions;
using Ordini.Api.Filters;
using Ordini.Api.Hubs;
using Ordini.Api.Services;
using Ordini.Api.Validators;
using Ordini.Contracts.Events;
using Ordini.Contracts.Models;
using RabbitMQ.Client;
using Serilog;
using System.Text;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

// Aggiungi i servizi al container.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configurazione JWT e abilitazione dell'autenticazione
builder.Services.AddJwtAuthentication(configuration);
builder.Services.AddAuthorization();


// Registra il  servizio di tipo `Scoped`  
//Scoped mantiene lo stesso servizio per la durata della richiesta HTTP.
builder.Services.AddScoped<OrdineService>();

// Registra i validatori FluentValidation
builder.Services.AddValidatorsFromAssemblyContaining<OrdineValidator>();

// --- Configurazione RabbitMQ ---
// Registra la connessione a RabbitMQ come servizio Singleton
// Singleton mantiene la stessa istanza per tutta la durata dell'applicazione.
builder.Services.AddSingleton(sp =>
{
    var factory = new ConnectionFactory()
    {
        HostName = configuration["RabbitMQ:HostName"],
        UserName = configuration["RabbitMQ:UserName"],
        Password = configuration["RabbitMQ:Password"]
    };

    return factory.CreateConnection();
});

// Registra il canale RabbitMQ come servizio Scoped
// Scoped crea una nuova istanza per ogni richiesta HTTP.
builder.Services.AddScoped(sp =>
{
    var connection = sp.GetRequiredService<IConnection>();

    return connection.CreateModel();
});

// Configurazione Serilog
builder.Services.AddHttpContextAccessor();
builder.Host.UseSerilog((context, services, logConfig) =>
{
    SerilogConfiguration.ConfigureSerilog(context, services, logConfig);
});

// Configurazione gestione globale delle eccezioni
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Aggiunge il supporto a CORS per permettere al client Angular di connettersi
// Definisce una policy CORS specifica per il client Angular
var AngularClientPolicy = "AngularClientPolicy";
builder.Services.AddCors(options =>
{
    options.AddPolicy(AngularClientPolicy, policy =>
    {
        policy.WithOrigins("http://localhost:4200") // URL del client Angular
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials(); // Essenziale per SignalR
    });
});

// Aggiunge i servizi necessari per SignalR
builder.Services.AddSignalR();

// --- Parte 2: Costruzione e configurazione della pipeline ---
var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Applica la policy CORS 
app.UseCors(AngularClientPolicy);

//app.UseHttpsRedirection(); // Disabilitato per semplicità in ambiente di sviluppo
app.UseAuthentication(); // <-- Aggiungi middleware di autenticazione
app.UseAuthorization();  // <-- Aggiungi middleware di autorizzazione

// Configura SignalR e mappa l'hub
// Nella pipeline, prima di MapEndpoints
app.MapHub<OrderStatusHub>("/orderStatusHub");

MapEndpoints(app);

app.Run();

// --- Parte 3: Mappatura degli endpoint ---
void MapEndpoints(IEndpointRouteBuilder app)
{
    app.MapGet("/", () => "Ordini Web Api Avviata!");

    var ordiniGroup = app.MapGroup("/api/ordini").RequireAuthorization();

    ordiniGroup.MapGet("/{id}", async (string id, OrdineService ordineService) =>
    {
        // Ora l'API può di nuovo usare OrdineService per le letture
        var ordine = await ordineService.GetOrdineByIdAsync(id);

        return ordine is not null ? Results.Ok(ordine) : Results.NotFound();
    })
    .WithName("GetOrdineById")
    .RequireAuthorization(new AuthorizeAttribute { Roles = "User,Admin" });

    // POST: Pubblica un EVENTO per avviare la saga coreografata
    ordiniGroup.MapPost("/", (Ordine nuovoOrdine, IModel channel) =>
    {
        var newguid = Guid.NewGuid();
        nuovoOrdine.Id = newguid.ToString();

        // 1. CREA L'EVENTO INIZIALE
        var evento = new OrdineRichiestoEvent
        {
            SagaId = newguid,
            Ordine = nuovoOrdine
        };

        var messageBody = JsonSerializer.Serialize(evento);
        var body = Encoding.UTF8.GetBytes(messageBody);

        // 2. PUBBLICA SULL'EXCHANGE DEGLI EVENTI
        // Usiamo un nuovo exchange di tipo Topic, perfetto per l'EDA. 
        // Permette di avere più consumatori per lo stesso evento
        // Usa una routing key descrittiva.
        channel.ExchangeDeclare("saga.eventi.exchange", ExchangeType.Topic, durable: true);
        channel.BasicPublish(
            exchange: "saga.eventi.exchange",
            routingKey: "api.ordine.richiesto",
            basicProperties: null,
            body: body);

        // 3. LA RISPOSTA AL CLIENT NON CAMBIA
        return Results.Accepted(value: new { sagaId = evento.SagaId });
    })
    .WithName("RichiediNuovoOrdine")
    .AddEndpointFilter<ValidationFilter<Ordine>>()
    .AllowAnonymous(); //TODO : Rimuovere per la produzione
    //.RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });

    // PUT: Pubblica un EVENTO per aggiornare un ordine esistente
    ordiniGroup.MapPut("/{id}", (string id, Ordine ordineDaModificare, IModel channel) =>
    {
        // 1. CREA L'EVENTO DI MODIFICA
        var evento = new OrdineModificatoEvent
        {
            OrdineId = id,
            DatiModificati = ordineDaModificare
        };

        var messageBody = JsonSerializer.Serialize(evento);
        var body = Encoding.UTF8.GetBytes(messageBody);

        // 2. PUBBLICA SULL'EXCHANGE DEGLI EVENTI
        channel.BasicPublish(
            exchange: "saga.eventi.exchange",
            routingKey: "api.ordine.modifica.richiesta", // Routing key specifica per la modifica
            basicProperties: null,
            body: body);

        return Results.Accepted(value: new { sagaId = evento.SagaId });
    })
    .AddEndpointFilter<ValidationFilter<Ordine>>()
    .RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });

    // DELETE: Pubblica un comando per eliminare un ordine esistente
    ordiniGroup.MapDelete("/{id:guid}", (Guid id, IModel channel) =>
    {
        // 1. CREA L'EVENTO DI CANCELLAZIONE
        var evento = new OrdineCancellazioneRichiestaEvent
        {
            OrdineId = id
        };

        var messageBody = JsonSerializer.Serialize(evento);
        var body = Encoding.UTF8.GetBytes(messageBody);

        // 2. PUBBLICA SULL'EXCHANGE DEGLI EVENTI
        channel.BasicPublish(
            exchange: "saga.eventi.exchange",
            routingKey: "api.ordine.cancellazione.richiesta", // Routing key specifica
            basicProperties: null,
            body: body);

        return Results.Accepted(value: new { sagaId = evento.SagaId });
    })
    .RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" });
}




