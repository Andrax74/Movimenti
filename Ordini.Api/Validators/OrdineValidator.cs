using FluentValidation;
using Ordini.Contracts.Models;

namespace Ordini.Api.Validators
{
    public class OrdineValidator : AbstractValidator<Ordine>
    {
        public OrdineValidator()
        {
            RuleFor(o => o.CodiceCliente)
                    .NotEmpty().WithMessage("Il codice cliente è obbligatorio.");

            RuleFor(o => o.Data)
                    .LessThanOrEqualTo(DateTime.Now).WithMessage("La data dell'ordine non può essere nel futuro.");

            RuleFor(o => o.Dettagli)
                    .NotEmpty().WithMessage("L'ordine deve contenere almeno un dettaglio.");

            // Regola per validare ogni elemento nella collezione di dettagli
            RuleForEach(o => o.Dettagli).SetValidator(new DettOrdineValidator());
        }
    }
}
