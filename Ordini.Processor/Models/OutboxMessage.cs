using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Processor.Models
{
    /// <summary>
    /// Rappresenta un messaggio salvato nella tabella Outbox, pronto per essere pubblicato.
    /// </summary>
    public class OutboxMessage
    {
        public Guid Id { get; set; }
        public DateTime OccurredOnUtc { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Payload { get; set; } = string.Empty;
    }
}
