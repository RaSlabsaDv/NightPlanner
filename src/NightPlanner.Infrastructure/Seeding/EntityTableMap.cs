using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace NightPlanner.Infrastructure.Seeding;

/// <summary>
/// Table name, columns and provider values of an entity type, read from the EF model: column names, store types,
/// complex properties (including optional ones), backing fields and value converters. Bulk COPY and the canonical
/// dumps use this, so a column added to the model later needs no change here.
/// </summary>
internal sealed class EntityTableMap
{
    private EntityTableMap(string table, IReadOnlyList<ColumnMap> columns, string? identityColumn)
    {
        Table = table;
        Columns = columns;
        IdentityColumn = identityColumn;
    }

    public string Table { get; }
    public IReadOnlyList<ColumnMap> Columns { get; }

    /// <summary>Identity primary-key column whose sequence must follow explicitly inserted ids.</summary>
    public string? IdentityColumn { get; }

    public static EntityTableMap For(IModel model, Type clrType)
    {
        var entityType = model.FindEntityType(clrType)
            ?? throw new InvalidOperationException($"{clrType.Name} is not part of the EF model.");
        var table = entityType.GetTableName()
            ?? throw new InvalidOperationException($"{clrType.Name} is not mapped to a table.");
        var store = StoreObjectIdentifier.Table(table, entityType.GetSchema());

        var columns = new List<ColumnMap>();
        foreach (var property in entityType.GetProperties())
        {
            // Store-generated on every write (xmin row version): never inserted.
            if (property.ValueGenerated == ValueGenerated.OnAddOrUpdate)
                continue;
            if (property.IsShadowProperty())
                throw new NotSupportedException($"Shadow property {clrType.Name}.{property.Name} has no CLR value to copy.");
            var getter = property.GetGetter();
            columns.Add(Column(property, store, entity => getter.GetClrValueUsingContainingEntity(entity)));
        }

        foreach (var complex in entityType.GetComplexProperties())
        {
            var complexGetter = complex.GetGetter();
            foreach (var property in complex.ComplexType.GetProperties())
            {
                var getter = property.GetGetter();
                columns.Add(Column(property, store, entity =>
                    complexGetter.GetClrValueUsingContainingEntity(entity) is null
                        ? null // optional complex property not set → all its columns are NULL
                        : getter.GetClrValueUsingContainingEntity(entity)));
            }
        }

        var key = entityType.FindPrimaryKey();
        var identity = key is { Properties.Count: 1 }
            && key.Properties[0].GetValueGenerationStrategy() is NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                or NpgsqlValueGenerationStrategy.IdentityAlwaysColumn
            ? key.Properties[0].GetColumnName(store)
            : null;

        return new EntityTableMap(table, columns, identity);
    }

    private static ColumnMap Column(IProperty property, StoreObjectIdentifier store, Func<object, object?> read)
    {
        var name = property.GetColumnName(store)
            ?? throw new InvalidOperationException($"{property.DeclaringType.DisplayName()}.{property.Name} has no column.");
        var converter = property.GetTypeMapping().Converter;
        return new ColumnMap(name, property.GetColumnType(), entity =>
        {
            var value = read(entity);
            return value is null || converter is null ? value : converter.ConvertToProvider(value);
        });
    }
}

/// <param name="StoreType">PostgreSQL type as in the model (e.g. <c>bigint</c>, <c>text[]</c>, <c>timestamp with time zone</c>).</param>
/// <param name="Read">Provider value (after value conversion) of this column for an entity; null for SQL NULL.</param>
internal sealed record ColumnMap(string Name, string StoreType, Func<object, object?> Read);
