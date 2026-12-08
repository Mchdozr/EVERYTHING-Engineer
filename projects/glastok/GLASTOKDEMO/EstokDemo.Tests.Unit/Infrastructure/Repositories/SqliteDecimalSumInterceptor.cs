using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// SQLite test sağlayıcısı decimal toplayamaz (EF Core 8: "SQLite cannot apply aggregate operator
/// 'Sum' on expressions of type 'decimal'"). Üretim (SQL Server) decimal toplar; raporların aynı
/// LINQ sorgusunu SQLite testlerinde de çalıştırmak için Sum(decimal) çağrıları derlemeden önce
/// Sum(double) → decimal'e çevrilir. Yalnızca testlerde kullanılır.
/// </summary>
internal sealed class SqliteDecimalSumInterceptor : IQueryExpressionInterceptor
{
    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData) =>
        new DecimalSumRewriter().Visit(queryExpression);

    private sealed class DecimalSumRewriter : ExpressionVisitor
    {
        private static readonly MethodInfo DoubleSum = typeof(Enumerable).GetMethods()
            .Single(method => method.Name == nameof(Enumerable.Sum)
                && method.IsGenericMethodDefinition
                && method.GetParameters().Length == 2
                && method.GetParameters()[1].ParameterType.GetGenericArguments()[1] == typeof(double));

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(Enumerable)
                && node.Method.Name == nameof(Enumerable.Sum)
                && node.Method.IsGenericMethod
                && node.Type == typeof(decimal)
                && node.Arguments is [var source, LambdaExpression selector])
            {
                var asDouble = Expression.Lambda(
                    Expression.Convert(Visit(selector.Body), typeof(double)),
                    selector.Parameters);
                var sum = Expression.Call(
                    DoubleSum.MakeGenericMethod(node.Method.GetGenericArguments()[0]),
                    Visit(source),
                    asDouble);
                return Expression.Convert(sum, typeof(decimal));
            }

            return base.VisitMethodCall(node);
        }
    }
}
