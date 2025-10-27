using Ordini.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    public class OrdineModificatoEvent
    {
        public Guid SagaId { get; set; } = Guid.NewGuid();
        public string OrdineId { get; set; } = string.Empty;
        public Ordine DatiModificati { get; set; } = new();
    }
}
