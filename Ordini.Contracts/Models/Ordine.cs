namespace Ordini.Contracts.Models
{
    public class Ordine
    {
        public string Id { get; set; } = string.Empty; // Identificatore univoco dell'ordine
        public DateTime Data { get; set; }
        public string? NumProg { get; set; }
        public string? IdPdv { get; set; }
        public string? CodiceCliente { get; set; }
        public string? Note { get; set; }
        public short Stato { get; set; }
        public List<DettaglioOrdine> Dettagli { get; set; } = new(); // Lista dei dettagli
    }
}
