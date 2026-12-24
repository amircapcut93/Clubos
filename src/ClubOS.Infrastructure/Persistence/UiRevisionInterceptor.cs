using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ClubOS.Infrastructure.Persistence;

/// <summary>
/// شماره نسخه داده برای رابط کاربری: هر نوشتن موفق در هر DbContext آن را جلو می‌برد.
/// UI با همین عدد می‌پرسد «چیزی عوض شده؟» و snapshot کامل فقط هنگام تغییر ساخته می‌شود.
/// </summary>
public sealed class UiRevisionInterceptor : DbTransactionInterceptor, ISaveChangesInterceptor
{
    public static readonly UiRevisionInterceptor Instance = new();
    private static long _value;

    public static long Current => Interlocked.Read(ref _value);
    public static void Bump() => Interlocked.Increment(ref _value);

    public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (result > 0) Bump();
        return result;
    }

    public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (result > 0) Bump();
        return ValueTask.FromResult(result);
    }

    // SavedChanges قبل از Commit شلیک می‌شود؛ بدون این دو، snapshot قدیمی می‌توانست با شماره تازه کش شود.
    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Bump();

    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Bump();
        return Task.CompletedTask;
    }
}
