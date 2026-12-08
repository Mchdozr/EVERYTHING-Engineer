namespace EstokDemo.Core.Entities;

/// <summary>
/// Belge türü ve yıl başına son verilen numara (EŞZ-01). Numara, belgeyi ekleyen transaction'ın
/// içinde bu satır kilitlenerek alınır: eşzamanlı isteklerde çakışmasız, rollback'te boşluksuz.
/// </summary>
public class DocumentCounter
{
    public string DocumentType { get; set; } = string.Empty;
    public int Year { get; set; }
    public int LastNumber { get; set; }
}
