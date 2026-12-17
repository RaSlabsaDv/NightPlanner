using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NightPlanner.Domain.Common;

namespace NightPlanner.Infrastructure.Persistence.Configurations;

internal static class ModelBuilderExtensions
{
    /// <summary>Maps a <see cref="TimeInterval"/> to start/end columns with an <c>end &gt; start</c> check.</summary>
    public static EntityTypeBuilder<T> HasInterval<T>(
        this EntityTypeBuilder<T> builder,
        System.Linq.Expressions.Expression<Func<T, TimeInterval>> interval,
        string table,
        string startColumn = "start_at",
        string endColumn = "end_at")
        where T : class
    {
        builder.ComplexProperty(interval, c =>
        {
            c.Property(i => i.Start).HasColumnName(startColumn).IsRequired();
            c.Property(i => i.End).HasColumnName(endColumn).IsRequired();
        });
        builder.ToTable(t => t.HasCheckConstraint($"ck_{table}_{endColumn}_after_{startColumn}", $"{endColumn} > {startColumn}"));
        return builder;
    }

    /// <summary>
    /// Rejects ±infinity in timestamp/date columns. PostgreSQL accepts them; Npgsql maps them to DateTime/DateOnly
    /// MinValue/MaxValue, sentinels the domain rejects as real instants. NULL passes (isfinite(NULL) is NULL).
    /// </summary>
    public static EntityTypeBuilder<T> HasFiniteTimes<T>(this EntityTypeBuilder<T> builder, string table, params string[] columns)
        where T : class
    {
        var condition = string.Join(" AND ", columns.Select(c => $"isfinite({c})"));
        builder.ToTable(t => t.HasCheckConstraint($"ck_{table}_times_finite", condition));
        return builder;
    }

    /// <summary>Stores an enum as text and restricts the column to the enum's names.</summary>
    public static EntityTypeBuilder<T> HasEnumCheck<T, TEnum>(this EntityTypeBuilder<T> builder, string table, string column)
        where T : class
        where TEnum : struct, Enum
    {
        var values = string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"));
        builder.ToTable(t => t.HasCheckConstraint($"ck_{table}_{column}_enum", $"{column} IN ({values})"));
        return builder;
    }
}
