namespace EstokDemo.Core.Exceptions;

/// <summary>
/// Varlık bulunamadığında fırlatılan exception
/// </summary>
public class NotFoundException : Exception
{
    public NotFoundException(string entityName, object? key = null)
        : base(key != null 
            ? $"{entityName} (Id: {key}) bulunamadı." 
            : $"{entityName} bulunamadı.")
    {
        EntityName = entityName;
        Key = key;
    }

    public string EntityName { get; }
    public object? Key { get; }
}

