namespace Ordini.Contracts.Models
{
    public class DettaglioOrdine
    {
        public long Id { get; set; }
        public string IdOrdine { get; set; } = string.Empty; // Collegamento all'ordine principale
        public string? CodArt { get; set; }
        public double Qta { get; set; }
        public decimal Prezzo { get; set; }
       
    }
}
