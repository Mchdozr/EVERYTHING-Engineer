using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EstokDemo.API.Common;

/// <summary>
/// Tüm controller action'larında <c>id</c> adlı route parametresini doğrular.
/// 0 veya negatif geldiğinde repository'ye gitmeden 400 Bad Request döner.
///
/// Sadece "id" route parametresine bakar — query string'deki nullable int filtre
/// parametreleri (productId, warehouseId vb.) etkilenmez. Bu sayede
/// <c>?productId=null</c> kullanım pattern'i bozulmaz.
/// </summary>
public class PositiveIdValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionArguments.TryGetValue("id", out var idValue)
            && idValue is int idInt && idInt < 1)
        {
            // GUVENLIK: Echo back yapmiyoruz — gelen idInt'i mesaja yazmak zararsiz gibi
            // gozukse de tutarli olmak ve scanner'lara reflected response surface bilgisi
            // vermemek icin sabit mesaj donuyoruz.
            context.Result = new BadRequestObjectResult("Geçersiz ID. ID 1 veya daha büyük olmalıdır.");
            return;
        }

        await next();
    }
}
