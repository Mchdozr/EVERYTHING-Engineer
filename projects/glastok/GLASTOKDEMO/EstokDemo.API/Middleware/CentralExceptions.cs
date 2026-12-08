using EstokDemo.Core.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.API.Middleware;

/// <summary>
/// <see cref="GlobalExceptionHandlerMiddleware"/>'in anlamlı durum koduna ve kullanıcı mesajına çevirdiği
/// istisnalar: doğrulama (400), bulunamadı (404), çakışma / tekillik (409). Controller'ların genel
/// catch blokları bunları yutup 500 dönmemeli (FON-02: ürünü olan kategoriyi silmek 500 veriyordu;
/// EŞZ-02: çakışmalar 500 dönüyordu).
/// </summary>
public static class CentralExceptions
{
    public static bool IsMapped(Exception ex)
        => ex is DbUpdateException or ValidationException or NotFoundException;
}
