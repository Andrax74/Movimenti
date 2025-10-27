using FluentValidation;
using Ordini.Contracts.Models;

namespace Ordini.Api.Validators
{
    public class DettOrdineValidator : AbstractValidator<DettaglioOrdine>
    {
        public DettOrdineValidator()
        {
            RuleFor(d => d.CodArt)
                    .NotEmpty().WithMessage("Il codice articolo è obbligatorio.")
                             .MaximumLength(50).WithMessage("Il codice articolo non può superare i 50 caratteri.");

            RuleFor(d => d.Qta)
                    .GreaterThan(0).WithMessage("La quantità deve essere maggiore di zero.");

            RuleFor(d => d.Prezzo)
                    .GreaterThanOrEqualTo(0).WithMessage("Il prezzo non può essere negativo.");
        }
    }
}
