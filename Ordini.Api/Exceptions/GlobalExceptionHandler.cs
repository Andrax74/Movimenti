using Microsoft.AspNetCore.Diagnostics;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;

namespace Ordini.Api.Exceptions
{
    /// <summary>
    /// Classe per la gestione globale delle eccezioni.
    /// </summary>
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> _logger;
        private readonly IHostEnvironment _env;

        // 1. Aggiungiamo le dipendenze necessarie
        public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IHostEnvironment env)
        {
            _logger = logger;
            _env = env;
        }

        // Metodo per gestire le eccezioni
        public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
        {
            // 2. Reperiamo il TraceId per un tracking efficace degli errori
            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

            // 3. Usiamo lo switch sull'eccezione per determinare la risposta corretta
            var (statusCode, title, details, errors) = exception switch
            {
                // Gestione della eccezione NOT FOUND
                NotFoundException nf => (
                    StatusCodes.Status404NotFound,
                    "Risorsa non trovata",
                    nf.Message,
                    null as object // Specifica il tipo per coerenza
                ),
                // Caso generico per tutte le altre eccezioni
                _ => (
                    StatusCodes.Status500InternalServerError,
                    "Errore interno del server.",
                    // Mostra i dettagli dell'errore solo in ambiente di sviluppo
                    _env.IsDevelopment() ? exception.Message : "Si è verificato un errore inaspettato.",
                    null as object
                )
            };

            // 4. Creiamo il corpo della risposta personalizzato
            var problem = new
            {
                status = statusCode,
                title,
                detail = details,
                traceId,
                errors
            };

            // 5. Logghiamo l'errore con informazioni contestuali
            _logger.LogError(
                exception,
                "❌ Errore gestito. StatusCode: {StatusCode}, TraceId: {TraceId}, Path: {Path}",
                statusCode,
                traceId,
                httpContext.Request.Path);

            // 6. Scriviamo la risposta JSON al client
            httpContext.Response.StatusCode = statusCode;
            await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);

            return true;


        }
    }
}
