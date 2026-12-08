namespace EstokDemo.Core.Entities;

/// <summary>
/// İstemcinin gönderdiği <c>Idempotency-Key</c> ile tamamlanmış işlemin sonucu (FON-06). Aynı anahtarla
/// tekrar gelen istek (ağ kopması sonrası tekrar gönderim, çift tıklama) yeni kayıt açmak yerine ilk
/// sonucu döner. Anahtar kullanıcı başınadır.
/// </summary>
public class IdempotencyRecord
{
    public int UserId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public int? ResultId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
