using FluentValidation;

namespace Ordini.Api.Filters
{
    /// <summary>
    /// // Filtro di validazione generico degli endpoint.
    /// // Utilizza FluentValidation per validare gli oggetti di tipo T.
    /// </summary>
    public class ValidationFilter<T> : IEndpointFilter where T : class
    {
        private readonly IValidator<T> _validator;

        public ValidationFilter(IValidator<T> validator)
        {
            _validator = validator;
        }

        public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
        {
            // Cerca tra tutti i parametri dell'endpoint quello che corrisponde al tipo T (es. Ordine)
            var argumentToValidate = context.Arguments.FirstOrDefault(arg => arg is T);

            // Se non trova un parametro di quel tipo, salta la validazione e procede
            if (argumentToValidate is null)
            {
                return await next(context);
            }

            // Esegue la validazione sull'oggetto trovato
            var validationResult = await _validator.ValidateAsync((T)argumentToValidate);

            if (!validationResult.IsValid)
            {
                // Se la validazione fallisce, restituisce un 400 Bad Request
                return Results.ValidationProblem(validationResult.ToDictionary());
            }

            // Se la validazione ha successo, procede con l'esecuzione dell'endpoint.
            return await next(context);
        }
    }
}
