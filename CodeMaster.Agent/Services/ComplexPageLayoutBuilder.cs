using CodeMaster.Agent.Contracts;
using CodeMaster.Application.Services.CodeGen;

namespace CodeMaster.Agent.Services;

/// <summary>
/// Synthesises a real complex-page layout from a business-plan page declaration.
///
/// A <see cref="BusinessPageDefinition"/> only carries a key, an entity reference, a page type
/// and a display name. Without this builder the compiler could only emit the empty page root
/// <c>{"root":{"children":[]}}</c>, which is exactly how projects ended up with blank complex
/// pages that had no menu and never rendered. Everything here is deterministic and derived from
/// the entity fields the model already declared, so the page that reaches the designer is a
/// usable table instead of an empty canvas.
///
/// Scope for now: only list-shaped pages are synthesised. Detail and form pages need a
/// single-record data source, and the compiler's automatic source is a collection service, so
/// generating them would produce a table-shaped page that cannot load anything. They are skipped
/// instead of being created blank.
/// </summary>
internal static class ComplexPageLayoutBuilder
{
    /// <summary>Audit/soft-delete columns that only add noise to a list page.</summary>
    private static readonly HashSet<string> HiddenFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CreateTime", "UpdateTime", "DeleteTime",
        "CreateBy", "UpdateBy", "CreateUserId", "UpdateUserId", "DeleteUserId",
        "IsDeleted", "DeletedBy", "TenantId"
    };

    /// <summary>Upper bound on generated columns so a wide entity does not produce an unreadable table.</summary>
    private const int MaxColumns = 8;

    /// <summary>One component binding the page needs in order to render real data.</summary>
    public sealed record BindingSpec(string ComponentId, string BindingRole, string? FieldName, string? Label);

    public sealed record Result(string LayoutJson, IReadOnlyList<BindingSpec> Bindings)
    {
        public static readonly Result None = new(string.Empty, Array.Empty<BindingSpec>());

        public bool HasLayout => !string.IsNullOrWhiteSpace(LayoutJson);
    }

    /// <summary>
    /// Builds the layout for one declared page. Returns <see cref="Result.None"/> when the page
    /// cannot be turned into something usable — the caller must then skip the page entirely rather
    /// than persisting an empty shell.
    /// </summary>
    public static Result Build(BusinessPageDefinition page, BusinessEntityDefinition entity, string pageKey)
    {
        if (!IsListPage(page.PageType))
            return Result.None;

        var fields = SelectDisplayFields(entity);
        if (fields.Count == 0)
            return Result.None;

        var key = NormalizeIdPart(pageKey, "page");
        var tree = PageLayoutTree.Empty();
        var bindings = new List<BindingSpec>(fields.Count + 1);

        var row = new PageLayoutNode { Type = "row", ComponentId = $"{key}_row" };
        var column = new PageLayoutNode { Type = "column", ComponentId = $"{key}_column", Span = 24 };
        var table = new PageLayoutNode { Type = "table", ComponentId = $"{key}_table" };
        table.Props["border"] = "true";
        table.Props["stripe"] = "true";

        foreach (var field in fields)
        {
            var fieldId = $"{key}_col_{NormalizeIdPart(field.TechnicalName, "field")}";
            var label = string.IsNullOrWhiteSpace(field.DisplayName) ? field.TechnicalName : field.DisplayName.Trim();
            var columnNode = new PageLayoutNode { Type = "table-column", ComponentId = fieldId };
            // The generator only derives prop/label from a resolved binding. Writing them on the
            // node as well keeps the column readable when the binding cannot be resolved.
            columnNode.Props["prop"] = ToCamelCase(field.TechnicalName);
            columnNode.Props["label"] = label;
            table.Children.Add(columnNode);
            bindings.Add(new BindingSpec(fieldId, "Column", field.TechnicalName, label));
        }

        var pagination = new PageLayoutNode { Type = "pagination", ComponentId = $"{key}_pagination" };
        pagination.Props["layout"] = "total, sizes, prev, pager, next";

        column.Children.Add(table);
        column.Children.Add(pagination);
        row.Children.Add(column);
        tree.Root.Children.Add(row);

        try
        {
            tree.Validate();
        }
        catch (InvalidOperationException)
        {
            return Result.None;
        }

        bindings.Insert(0, new BindingSpec(table.ComponentId, "Table", null, null));
        return new Result(tree.ToJson(), bindings);
    }

    /// <summary>
    /// Accepts the page-type keywords the business-plan contract documents ("index", "add",
    /// "edit", "detail") plus the spellings models actually emit.
    /// </summary>
    public static bool IsListPage(string? pageType)
    {
        var normalized = (pageType ?? string.Empty).Trim().ToLowerInvariant();
        return normalized is "index" or "list" or "query" or "table" or "" or "grid";
    }

    /// <summary>
    /// Picks the columns worth showing. Primary keys are dropped (the record id is noise in a
    /// list) together with audit columns; the remainder keeps the model's declaration order.
    /// </summary>
    private static List<BusinessFieldDefinition> SelectDisplayFields(BusinessEntityDefinition entity)
    {
        var result = new List<BusinessFieldDefinition>();
        foreach (var field in entity.Fields)
        {
            if (string.IsNullOrWhiteSpace(field.TechnicalName))
                continue;
            if (HiddenFieldNames.Contains(field.TechnicalName.Trim()))
                continue;
            if (IsPrimaryKey(field))
                continue;
            result.Add(field);
            if (result.Count >= MaxColumns)
                break;
        }
        return result;
    }

    private static bool IsPrimaryKey(BusinessFieldDefinition field)
        => !string.IsNullOrWhiteSpace(field.Role) &&
           field.Role.Contains("primary key", StringComparison.OrdinalIgnoreCase);

    private static string ToCamelCase(string value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "value";
        return char.ToLowerInvariant(trimmed[0]) + trimmed[1..];
    }

    /// <summary>Layout component ids must match <c>^[A-Za-z0-9_-]+$</c>.</summary>
    private static string NormalizeIdPart(string? value, string fallback)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var ch in value ?? string.Empty)
        {
            if (char.IsLetterOrDigit(ch)) builder.Append(char.ToLowerInvariant(ch));
            else if (ch is '_' or '-') builder.Append('_');
        }
        var normalized = builder.ToString().Trim('_');
        return normalized.Length == 0 ? fallback : normalized;
    }
}
