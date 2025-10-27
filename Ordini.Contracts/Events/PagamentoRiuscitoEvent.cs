namespace Ordini.Contracts.Events
{
    /// <summary>
    /// Pubblicato da Pagamenti.Processor quando il pagamento per un ordine
    /// è stato elaborato con successo.
    /// </summary>
    public class PagamentoRiuscitoEvent
    {
        public string OrdineId { get; set; } = string.Empty;
    }
}
