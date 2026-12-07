using CodeMaster.Domain.Entities.CodeGen;
using CodeMaster.Application.Services.CodeGen.Relations;
using Scriban;
using Scriban.Runtime;
using SqlSugar;

namespace CodeMaster.Application.Services.CodeGen;

/// <summary>
/// </summary>
public class CodeGeneratorService
{
    private readonly ISqlSugarClient _db;
    private readonly string _templatePath;

    private static readonly Dictionary<string, HashSet<string>> InterfaceFields = new()
    {
        ["IEntity"] = new() { "Id" },
        ["ITree"] = new() { "ParentId" },
        ["ITenant"] = new() { "TenantId" },
        ["IDept"] = new() { "DeptId", "DeptAncestors", "CreateUserId" },
        ["IAuditEntity"] = new() { "CreateUserId", "CreateBy", "CreateTime", "UpdateUserId", "UpdateBy", "UpdateTime" },
        ["ISoftDelete"] = new() { "IsDeleted", "DeleteTime", "DeleteBy", "DeleteUserId" }
    };

    private static readonly Dictionary<string, HashSet<string>> BaseClassFields = new()
    {
        ["EntityBase"] = new() { "Id", "CreateUserId", "CreateBy", "CreateTime", "UpdateUserId", "UpdateBy", "UpdateTime", "IsDeleted", "DeleteTime", "DeleteBy", "DeleteUserId", "Remark" },
        ["EntityBaseWithTenant"] = new() { "Id", "CreateUserId", "CreateBy", "CreateTime", "UpdateUserId", "UpdateBy", "UpdateTime", "IsDeleted", "DeleteTime", "DeleteBy", "DeleteUserId", "Remark", "TenantId" },
        ["EntityBaseWithDept"] = new() { "Id", "CreateUserId", "CreateBy", "CreateTime", "UpdateUserId", "UpdateBy", "UpdateTime", "IsDeleted", "DeleteTime", "DeleteBy", "DeleteUserId", "Remark", "TenantId", "DeptId", "DeptAncestors" },
        ["TreeEntityBase"] = new() { "Id", "CreateUserId", "CreateBy", "CreateTime", "UpdateUserId", "UpdateBy", "UpdateTime", "IsDeleted", "DeleteTime", "DeleteBy", "DeleteUserId", "Remark", "ParentId", "Ancestors" },
        ["TreeEntityBaseWithTenant"] = new() { "Id", "CreateUserId", "CreateBy", "CreateTime", "UpdateUserId", "UpdateBy", "UpdateTime", "IsDeleted", "DeleteTime", "DeleteBy", "DeleteUserId", "Remark", "ParentId", "Ancestors", "TenantId" },
    };

    public CodeGeneratorService(ISqlSugarClient db)
    {
        _db = db;
        _templatePath = ResolveTemplatePath();
    }

    #region Public methods

    /// <summary>
    /// </summary>
    public void ValidateConstraints(ModuleEntity entity, List<EntityField> fields)
    {
        if (!entity.IsReadOnly && !entity.HasPrimaryKey)
        {
            throw new Exception($"实体 {entity.Name} 非只读但未设置主键（HasPrimaryKey 必须为 true）");
        }
        if (entity.IsTree && !entity.HasPrimaryKey)
        {
            throw new Exception($"树形实体 {entity.Name} 必须启用主键");
        }

        foreach (var field in fields.Where(f => f.IsMultiple))
        {
            if (IsNumericDataType(field.DataType))
            {
                if (field.FormControlType == "select-table" || field.FormControlType == "cascader")
                {
                    continue;
                }
                throw new Exception($"字段 {field.Name} 为多选字段，数据类型不能为数值类型（当前: {field.DataType}），必须使用 string");
            }
        }

        foreach (var field in fields.Where(f => f.FormControlType == "cascader" && !string.IsNullOrEmpty(f.RelatedEntityName)))
        {
            var relatedEntity = _db.Queryable<ModuleEntity>()
                .Where(e => e.Name == field.RelatedEntityName)
                .First();

            if (relatedEntity != null && !relatedEntity.IsTree)
            {
                throw new Exception($"字段 {field.Name} 使用 cascader 控件，但关联表 {field.RelatedEntityName} 不是树形结构（IsTree 必须为 true）");
            }

            if (relatedEntity == null &&
                SystemReferenceEntityCatalog.TryGet(field.RelatedEntityName, out var referenceEntity) &&
                !referenceEntity.IsTree)
            {
                throw new Exception($"字段 {field.Name} 使用 cascader 控件，但关联源 {field.RelatedEntityName} 不是树形结构（IsTree 必须为 true）");
            }
        }

        foreach (var field in fields.Where(RemoteSelectDefinition.IsRemote))
        {
            if (string.IsNullOrWhiteSpace(field.RelatedEntityName))
                throw new Exception($"Remote select field '{field.Name}' must select a related entity.");
            var displayFields = RemoteSelectDefinition.ParseDisplayFields(field.RelatedEntityDisplayFields);
            if (displayFields.Count == 0)
                throw new Exception($"Remote select field '{field.Name}' must configure at least one display field.");
            _ = RemoteSelectDefinition.Parse(field);
        }
    }

    /// <summary>
    /// </summary>
    public string CalculateInterfaceList(ModuleEntity entity, bool excludeFramework = false, bool excludeEntity = false)
    {
        var interfaces = new List<string>();

        if (entity.HasPrimaryKey && !excludeEntity)
            interfaces.Add("IEntity");
        if (!excludeEntity)
        {
            if (entity.IsTree) interfaces.Add("ITree");
            if (entity.HasTenant) interfaces.Add("ITenant");
            if (entity.HasDataPermission) interfaces.Add("IDept");
            if (!excludeFramework)
            {
                if (entity.HasAudit) interfaces.Add("IAuditEntity");
                if (entity.HasSoftDelete) interfaces.Add("ISoftDelete");
            }
        }

        return interfaces.Count > 0 ? ", " + string.Join(", ", interfaces) : "";
    }

    /// <summary>
    /// </summary>
    public string CalculateBaseClassName(ModuleEntity entity)
    {
        return "IBaseEntity";
    }

    /// <summary>
    /// </summary>
    public bool IsInterfaceField(string fieldName, ModuleEntity entity, string? baseClassName = null)
    {
        if (baseClassName != null && BaseClassFields.TryGetValue(baseClassName, out var baseFields) && baseFields.Contains(fieldName))
            return true;

        if (entity.HasPrimaryKey && InterfaceFields["IEntity"].Contains(fieldName))
            return true;
        if (entity.IsTree && InterfaceFields["ITree"].Contains(fieldName))
            return true;
        if (entity.HasTenant && InterfaceFields["ITenant"].Contains(fieldName))
            return true;
        if (entity.HasDataPermission && InterfaceFields["IDept"].Contains(fieldName))
            return true;
        if (entity.HasAudit && InterfaceFields["IAuditEntity"].Contains(fieldName))
            return true;
        if (entity.HasSoftDelete && InterfaceFields["ISoftDelete"].Contains(fieldName))
            return true;

        return false;
    }

    private static string GetGenerationDataType(EntityField field)
    {
        var dataType = CSharpDataTypeNormalizer.Normalize(field.DataType).TrimEnd('?');
        if (field.IsMultiple &&
            (field.FormControlType == "select-table" || field.FormControlType == "cascader") &&
            IsNumericDataType(dataType))
        {
            return "string";
        }

        return dataType;
    }

    private static bool IsNumericDataType(string? dataType)
    {
        var normalized = CSharpDataTypeNormalizer.Normalize(dataType).TrimEnd('?');
        return normalized is "int" or "long" or "decimal" or "double" or "float" or "short" or "byte";
    }

    private static string? BuildRangeAttribute(EntityField field)
    {
        var minimum = NormalizeRangeBoundary(field.MinValue);
        var maximum = NormalizeRangeBoundary(field.MaxValue);
        if (minimum == null && maximum == null)
            return null;

        var dataType = GetGenerationDataType(field).TrimEnd('?');
        if (!TryGetNumericRangeBounds(dataType, out var typeMinimum, out var typeMaximum))
            return null;

        minimum ??= "0";
        maximum ??= typeMaximum;
        minimum = ResolveNumericLimit(minimum, dataType, typeMinimum, typeMaximum);
        maximum = ResolveNumericLimit(maximum, dataType, typeMinimum, typeMaximum);

        return $"[Range(typeof({dataType}), \"{EscapeAttributeString(minimum)}\", \"{EscapeAttributeString(maximum)}\")]";
    }

    private static string? NormalizeRangeBoundary(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string ResolveNumericLimit(
        string value,
        string dataType,
        string typeMinimum,
        string typeMaximum)
    {
        if (value.Equals($"{dataType}.MinValue", StringComparison.OrdinalIgnoreCase))
            return typeMinimum;
        if (value.Equals($"{dataType}.MaxValue", StringComparison.OrdinalIgnoreCase))
            return typeMaximum;

        return value.Replace("_", string.Empty, StringComparison.Ordinal);
    }

    private static bool TryGetNumericRangeBounds(
        string dataType,
        out string minimum,
        out string maximum)
    {
        (minimum, maximum) = dataType switch
        {
            "byte" => ("0", "255"),
            "short" => ("-32768", "32767"),
            "int" => ("-2147483648", "2147483647"),
            "long" => ("-9223372036854775808", "9223372036854775807"),
            "float" => ("-3.4028234663852886E+38", "3.4028234663852886E+38"),
            "double" => ("-1.7976931348623157E+308", "1.7976931348623157E+308"),
            "decimal" => ("-79228162514264337593543950335", "79228162514264337593543950335"),
            _ => (string.Empty, string.Empty)
        };

        return minimum.Length > 0;
    }

    private static string EscapeAttributeString(string value)
    {
        return value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
    }

    private static string BuildSugarColumnArguments(EntityField field)
    {
        if (field.IsIgnore)
            return "IsIgnore = true";

        var arguments = new List<string>();
        if (field.IsPrimaryKey)
            arguments.Add("IsPrimaryKey = true");

        arguments.Add($"ColumnName = \"{EscapeAttributeString(string.IsNullOrWhiteSpace(field.ColumnName) ? ToSnakeCase(field.Name) : field.ColumnName.Trim())}\"");

        if (field.MaxLength is > 0)
            arguments.Add($"Length = {field.MaxLength.Value}");
        else if (field.Precision is > 0)
            arguments.Add($"Length = {field.Precision.Value}");

        if (field.Scale is >= 0)
            arguments.Add($"DecimalDigits = {field.Scale.Value}");

        return string.Join(", ", arguments);
    }

    /// <summary>
    /// </summary>
    public ScriptObject BuildTemplateContext(
        ModuleEntity entity,
        List<EntityField> fields,
        List<OneToManyRelation> relations,
        string projectName,
        string moduleName,
        List<EntityRelation>? entityRelations = null)
    {
        entityRelations ??= new List<EntityRelation>();
        relations = OneToManyRelationDeduplicator.Deduplicate(relations);
        var baseClassName = CalculateBaseClassName(entity);
        var interfaceList = CalculateInterfaceList(entity);
        // Registered database views are the read-only, non-audited full-stack entities.
        // Carry an explicit marker into generated code so EF maps them with ToView.
        if (entity.GenerationMode == EntityGenerationMode.FullStack &&
            entity.IsReadOnly && !entity.HasAudit && !entity.HasSoftDelete &&
            !string.IsNullOrWhiteSpace(entity.TableName))
        {
            interfaceList += ", IViewEntity";
        }
        var dtoInterfaceList = string.Empty;
        var createUpdateDtoInterfaceList = string.Empty;

        fields = fields
            .GroupBy(f => f.Name)
            .Select(g => g.First())
            .ToList();

        var remoteSelectFields = BuildRemoteSelectFields(entity, fields, projectName, moduleName);

        var fieldList = fields.Select(f =>
        {
            var regexPattern = NormalizeRegexPattern(f.RegexPattern);
            var semantic = FieldSemanticMapper.Map(f);
            return new Dictionary<string, object?>
            {
            ["name"] = f.Name,
            ["name_lower"] = ToCamelCase(f.Name),
            ["description"] = f.Description,
            ["data_type"] = GetGenerationDataType(f),
            ["is_nullable"] = f.IsNullable,
            ["is_primary_key"] = f.IsPrimaryKey,
            ["is_required"] = f.IsRequired,
            ["is_system_field"] = f.IsSystemField,
            ["is_interface_field"] = IsInterfaceField(f.Name, entity, baseClassName),
            ["is_ignore"] = f.IsIgnore,
            ["sugar_column_args"] = BuildSugarColumnArguments(f),
            ["form_control_type"] = semantic.ControlType,
            ["select_data_source"] = f.SelectDataSource,
            ["select_options"] = f.SelectOptions,
            ["is_multiple"] = f.IsMultiple,
            ["related_entity_name"] = f.RelatedEntityName,
            ["related_entity_name_lower"] = f.RelatedEntityName != null ? ToCamelCase(f.RelatedEntityName) : null,
            ["related_entity_id_field"] = GetRelatedEntityIdField(f),
            ["related_entity_id_field_lower"] = ToCamelCase(GetRelatedEntityIdField(f)),
            ["related_entity_display_fields"] = f.RelatedEntityDisplayFields,
            ["result_mappings"] = f.ResultMappings,
            ["related_display_label"] = GetFirstDisplayField(f.RelatedEntityDisplayFields),
            ["related_display_fields_list"] = ParseDisplayFields(f.RelatedEntityDisplayFields),
            ["show_in_list"] = f.ShowInList,
            ["show_in_add_form"] = f.ShowInAddForm,
            ["show_in_edit_form"] = f.ShowInEditForm,
            ["show_in_detail"] = f.ShowInDetail,
            ["show_in_search"] = f.ShowInSearch,
            ["list_width"] = f.ListWidth,
            ["column_name"] = string.IsNullOrWhiteSpace(f.ColumnName) ? ToSnakeCase(f.Name) : f.ColumnName.Trim(),
            ["field_category"] = f.FieldCategory,
            ["formula"] = f.Formula,
            ["aggregate_type"] = f.AggregateType,
            ["aggregate_child_entity_id"] = f.AggregateChildEntityId,
            ["aggregate_child_field_name"] = f.AggregateChildFieldName,
            ["aggregate_separator"] = f.AggregateSeparator,
            ["min_value"] = string.IsNullOrEmpty(f.MinValue) ? null : f.MinValue,
            ["max_value"] = string.IsNullOrEmpty(f.MaxValue) ? null : f.MaxValue,
            ["range_attribute"] = BuildRangeAttribute(f),
            ["regex_pattern"] = regexPattern,
            ["has_regex_pattern"] = regexPattern != null,
            ["regex_pattern_literal"] = ToCSharpStringLiteral(regexPattern),
            ["is_email"] = f.IsEmail,
            ["is_phone"] = f.IsPhone,
            ["default_value"] = FormatDefaultValue(f),
            ["max_length"] = f.MaxLength,
            ["precision"] = f.Precision,
            ["scale"] = f.Scale,
                ["show_condition"] = f.ShowCondition,
                ["is_sortable"] = f.IsSortable,
            };
        }).ToList();

        var mainSelectTableEntityNames = new HashSet<string>(
            fields.Where(f => f.FormControlType == "select-table" && !string.IsNullOrEmpty(f.RelatedEntityName))
                  .Select(f => f.RelatedEntityName!));
        var mainDictFieldKeys = new Dictionary<string, string?>(
            fields.Where(f => f.SelectDataSource == "dict" && !string.IsNullOrEmpty(f.Name))
                  .Select(f => new KeyValuePair<string, string?>(f.Name, f.SelectOptions)));

        var relationList = new List<Dictionary<string, object?>>();
        var childSelectTableRefNames = new Dictionary<string, string>();
        var childDictRefNames = new Dictionary<string, string>();

        foreach (var r in relations)
        {
            // A one-to-many row outlives the child entity it points at: deleting a module or entity
            // does not remove the relations that reference it, and the rows stay in the project for
            // good. Generation is a read path, so a child that no longer resolves contributes no
            // child table instead of aborting the whole run — the change-set repair sweep is where
            // that metadata gets cleaned up. Throwing here meant one invisible stale row could stop
            // every later generation request for the project.
            var childEntity = _db.Queryable<ModuleEntity>().Where(e => e.Id == r.ChildEntityId).First();
            if (childEntity == null)
                continue;
            var childModule = _db.Queryable<ProjectModule>().Where(m => m.Id == childEntity.ModuleId).First();
            var childAllFields = _db.Queryable<EntityField>().Where(f => f.ModuleEntityId == r.ChildEntityId).OrderBy(f => f.OrderNum).ToList();
            var childFields = childAllFields
                .Where(f => !IsInterfaceField(f.Name, childEntity) && f.Name != r.ChildForeignKey)
                .Where(f => f.ShowInList || f.FormControlType == "select-table")
                .ToList();
            var childEditableFields = childAllFields
                .Where(f => !IsInterfaceField(f.Name, childEntity) && f.Name != r.ChildForeignKey)
                .Where(f => !f.IsPrimaryKey && f.ShowInAddForm)
                .ToList();

            var childFieldList = childFields.Select(f =>
            {
                var dict = new Dictionary<string, object?>
                {
                    ["name"] = f.Name,
                    ["name_lower"] = ToCamelCase(f.Name),
                    ["description"] = f.Description,
                    ["data_type"] = GetGenerationDataType(f),
                    ["is_nullable"] = f.IsNullable,
                    ["form_control_type"] = f.FormControlType,
                    ["select_data_source"] = f.SelectDataSource,
                    ["select_options"] = f.SelectOptions,
                    ["related_entity_name"] = f.RelatedEntityName,
                    ["related_entity_name_lower"] = f.RelatedEntityName != null ? ToCamelCase(f.RelatedEntityName) : null,
                    ["related_entity_id_field"] = GetRelatedEntityIdField(f),
                    ["related_entity_id_field_lower"] = ToCamelCase(GetRelatedEntityIdField(f)),
                    ["related_display_label"] = GetFirstDisplayField(f.RelatedEntityDisplayFields),
                    ["related_display_fields_list"] = ParseDisplayFields(f.RelatedEntityDisplayFields),
                    ["field_category"] = f.FieldCategory,
                    ["formula"] = f.Formula,
                    ["aggregate_type"] = f.AggregateType,
                    ["aggregate_child_entity_id"] = f.AggregateChildEntityId,
                    ["aggregate_child_field_name"] = f.AggregateChildFieldName,
                    ["aggregate_separator"] = f.AggregateSeparator,
                };

                if (f.FormControlType == "select-table" && !string.IsNullOrEmpty(f.RelatedEntityName))
                {
                    var defaultRefName = ToCamelCase(f.RelatedEntityName) + "Options";
                    if (mainSelectTableEntityNames.Contains(f.RelatedEntityName))
                    {
                        dict["ref_name"] = defaultRefName;
                    }
                    else if (childSelectTableRefNames.TryGetValue(f.RelatedEntityName, out var existingName))
                    {
                        dict["ref_name"] = existingName;
                    }
                    else
                    {
                        dict["ref_name"] = ToCamelCase(r.ChildEntityName) + f.RelatedEntityName + "Options";
                    }
                }

                return dict;
            }).ToList();

            var childEditableFieldList = childEditableFields.Select(f =>
            {
                var dict = new Dictionary<string, object?>
                {
                    ["name"] = f.Name,
                    ["name_lower"] = ToCamelCase(f.Name),
                    ["description"] = f.Description,
                    ["data_type"] = GetGenerationDataType(f),
                    ["is_nullable"] = f.IsNullable,
                    ["form_control_type"] = f.FormControlType,
                    ["select_data_source"] = f.SelectDataSource,
                    ["select_options"] = f.SelectOptions,
                    ["is_multiple"] = f.IsMultiple,
                    ["is_required"] = f.IsRequired,
                    ["related_entity_name"] = f.RelatedEntityName,
                    ["related_entity_name_lower"] = f.RelatedEntityName != null ? ToCamelCase(f.RelatedEntityName) : null,
                    ["related_entity_id_field"] = GetRelatedEntityIdField(f),
                    ["related_entity_id_field_lower"] = ToCamelCase(GetRelatedEntityIdField(f)),
                    ["related_entity_display_fields"] = f.RelatedEntityDisplayFields,
                    ["related_display_label"] = GetFirstDisplayField(f.RelatedEntityDisplayFields),
                    ["related_display_fields_list"] = ParseDisplayFields(f.RelatedEntityDisplayFields),
                    ["field_category"] = f.FieldCategory,
                    ["formula"] = f.Formula,
                    ["aggregate_type"] = f.AggregateType,
                    ["aggregate_child_entity_id"] = f.AggregateChildEntityId,
                    ["aggregate_child_field_name"] = f.AggregateChildFieldName,
                    ["aggregate_separator"] = f.AggregateSeparator,
                };

                if (f.FormControlType == "select-table" && !string.IsNullOrEmpty(f.RelatedEntityName))
                {
                    var defaultRefName = ToCamelCase(f.RelatedEntityName) + "Options";
                    if (mainSelectTableEntityNames.Contains(f.RelatedEntityName))
                    {
                        dict["ref_name"] = defaultRefName;
                        dict["is_shared"] = true;
                    }
                    else if (childSelectTableRefNames.TryGetValue(f.RelatedEntityName, out var existingName))
                    {
                        dict["ref_name"] = existingName;
                        dict["is_shared"] = true;
                    }
                    else
                    {
                        var refName = ToCamelCase(r.ChildEntityName) + f.RelatedEntityName + "Options";
                        dict["ref_name"] = refName;
                        dict["is_shared"] = false;
                        childSelectTableRefNames[f.RelatedEntityName] = refName;
                    }
                }
                else if (f.SelectDataSource == "dict" && !string.IsNullOrEmpty(f.Name))
                {
                    var defaultRefName = ToCamelCase(f.Name) + "Options";
                    var key = $"{f.Name}|{f.SelectOptions ?? ""}";
                    if (mainDictFieldKeys.TryGetValue(f.Name, out var mainOptions) && mainOptions == f.SelectOptions)
                    {
                        dict["ref_name"] = defaultRefName;
                        dict["is_shared"] = true;
                    }
                    else if (childDictRefNames.TryGetValue(key, out var existingName))
                    {
                        dict["ref_name"] = existingName;
                        dict["is_shared"] = true;
                    }
                    else
                    {
                        var refName = ToCamelCase(r.ChildEntityName) + f.Name + "Options";
                        dict["ref_name"] = refName;
                        dict["is_shared"] = false;
                        childDictRefNames[key] = refName;
                    }
                }

                return dict;
            }).ToList();

            relationList.Add(new Dictionary<string, object?>
            {
                ["master_field"] = ResolveRelationFieldName(fields, r.MasterField, entity.HasPrimaryKey),
                ["child_entity_id"] = r.ChildEntityId,
                ["child_entity_name"] = r.ChildEntityName,
                ["child_module_name"] = childModule?.ModuleName ?? moduleName,
                ["child_entity_name_lower"] = ToCamelCase(r.ChildEntityName),
                ["child_entity_name_all_lower"] = CodeGenNaming.ToPathSegment(r.ChildEntityName),
                ["child_entity_description"] = childEntity?.Description ?? r.ChildEntityName,
                ["child_foreign_key"] = ResolveRelationFieldName(childAllFields, r.ChildForeignKey, childEntity.HasPrimaryKey),
                ["child_fields"] = childFieldList,
                ["child_editable_fields"] = childEditableFieldList,
            });
        }

        var ownedOneRelationList = new List<Dictionary<string, object?>>();
        foreach (var relation in entityRelations
                     .Where(r => r.Cardinality == EntityRelationCardinality.OneToOne &&
                                 r.Ownership == EntityRelationOwnership.Owned)
                     .OrderBy(r => r.OrderNum)
                     .ThenBy(r => r.Id))
        {
            var sourceField = fields.FirstOrDefault(f => f.Name == relation.SourceField);
            if (sourceField == null &&
                entity.HasPrimaryKey &&
                string.Equals(relation.SourceField, "Id", StringComparison.OrdinalIgnoreCase))
            {
                sourceField = new EntityField
                {
                    ModuleEntityId = entity.Id,
                    Name = "Id",
                    Description = "Primary key",
                    DataType = "long",
                    IsPrimaryKey = true,
                    IsSystemField = true
                };
            }
            if (sourceField == null)
                throw new InvalidOperationException($"Owned relation source field does not exist: {relation.SourceField}");
            var targetEntity = _db.Queryable<ModuleEntity>()
                .Where(e => e.Id == relation.TargetEntityId)
                .First();
            if (targetEntity == null)
                throw new InvalidOperationException($"Owned relation target entity does not exist: {relation.TargetEntityId}");
            if (!targetEntity.HasPrimaryKey)
                throw new InvalidOperationException($"Owned relation target entity must have a primary key: {targetEntity.Name}");

            var targetModule = _db.Queryable<ProjectModule>()
                .Where(m => m.Id == targetEntity.ModuleId)
                .First();
            var targetModuleName = targetModule?.ModuleName ?? moduleName;
            ownedOneRelationList.Add(new Dictionary<string, object?>
            {
                ["id"] = relation.Id,
                ["relation_name"] = relation.RelationName,
                ["relation_name_lower"] = ToCamelCase(relation.RelationName),
                ["source_field"] = relation.SourceField,
                ["source_field_lower"] = ToCamelCase(relation.SourceField),
                ["source_data_type"] = GetGenerationDataType(sourceField),
                ["create_source_expression"] = relation.SourceField == "Id" ? "id" : $"entity.{relation.SourceField}",
                ["target_field"] = relation.TargetField,
                ["target_field_lower"] = ToCamelCase(relation.TargetField),
                ["target_entity_name"] = targetEntity.Name,
                ["target_entity_name_lower"] = ToCamelCase(targetEntity.Name),
                ["target_entity_description"] = targetEntity.Description,
                ["target_module_name"] = targetModuleName,
                ["target_module_name_lower"] = ToCamelCase(targetModuleName),
                ["target_module_name_all_lower"] = CodeGenNaming.ToPathSegment(targetModuleName),
                ["is_required"] = relation.IsRequired,
                ["delete_behavior"] = (int)relation.DeleteBehavior,
                ["delete_when_null"] = relation.DeleteBehavior == EntityRelationDeleteBehavior.Delete,
                ["keep_when_null"] = relation.DeleteBehavior == EntityRelationDeleteBehavior.Keep,
                ["target_has_soft_delete"] = targetEntity.HasSoftDelete,
            });
        }

        var allRelatedEntityNames = new HashSet<string>(
            fields.Where(f => (f.FormControlType == "select-table" || f.FormControlType == "cascader")
                        && !string.IsNullOrEmpty(f.RelatedEntityName))
                  .Select(f => f.RelatedEntityName!));

        foreach (var r in relations)
        {
            var childSelectFields = _db.Queryable<EntityField>()
                .Where(f => f.ModuleEntityId == r.ChildEntityId
                            && f.FormControlType == "select-table"
                            && !string.IsNullOrEmpty(f.RelatedEntityName))
                .ToList();
            foreach (var cf in childSelectFields)
                allRelatedEntityNames.Add(cf.RelatedEntityName!);
        }

        var entityNameToModule = new Dictionary<string, string>();
        if (allRelatedEntityNames.Count > 0)
        {
            var relatedEntities = _db.Queryable<ModuleEntity>()
                .Where(e => allRelatedEntityNames.Contains(e.Name) && e.ProjectId == entity.ProjectId)
                .ToList();

            if (relatedEntities.Count > 0)
            {
                var moduleIds = relatedEntities.Select(e => e.ModuleId).Distinct().ToList();
                var modules = _db.Queryable<ProjectModule>()
                    .Where(m => moduleIds.Contains(m.Id))
                    .ToList();

                foreach (var re in relatedEntities)
                {
                    var mod = modules.FirstOrDefault(m => m.Id == re.ModuleId);
                    entityNameToModule[re.Name] = mod?.ModuleName ?? moduleName;
                }
            }
        }

        foreach (var name in allRelatedEntityNames)
        {
            if (SystemReferenceEntityCatalog.TryGet(name, out var referenceEntity))
            {
                entityNameToModule[name] = referenceEntity.ApiModuleName;
            }
        }

        var relatedImports = allRelatedEntityNames.Select(name => new Dictionary<string, object?>
        {
            ["entity_name"] = name,
            ["entity_name_lower"] = SystemReferenceEntityCatalog.TryGet(name, out var referenceEntity)
                ? referenceEntity.ApiEntityName
                : ToCamelCase(name),
            ["entity_name_all_lower"] = CodeGenNaming.ToPathSegment(
                SystemReferenceEntityCatalog.TryGet(name, out var pathReferenceEntity)
                    ? pathReferenceEntity.ApiEntityName
                    : name),
            ["module_name_lower"] = entityNameToModule.TryGetValue(name, out var mn) ? ToCamelCase(mn) : ToCamelCase(moduleName),
            ["module_name_all_lower"] = CodeGenNaming.ToPathSegment(
                entityNameToModule.TryGetValue(name, out var pathModule) ? pathModule : moduleName),
        }).ToList();

        var searchFields = fieldList.Where(f => (bool)(f["show_in_search"] ?? false)).ToList();
        var listFields = fieldList.Where(f => (bool)(f["show_in_list"] ?? false) || (string?)(f["form_control_type"]) == "select-table").ToList();
        var addFields = fieldList.Where(f => (bool)(f["show_in_add_form"] ?? false) && !(bool)(f["is_primary_key"] ?? false)).ToList();
        var editFields = fieldList.Where(f => (bool)(f["show_in_edit_form"] ?? false) && !(bool)(f["is_primary_key"] ?? false)).ToList();
        var detailFields = fieldList.Where(f => (bool)(f["show_in_detail"] ?? false) || (string?)(f["form_control_type"]) == "select-table").ToList();
        var multipleFields = fieldList.Where(f => (bool)(f["is_multiple"] ?? false)).ToList();
        var dictFields = fieldList.Where(f => (string?)(f["select_data_source"]) == "dict").ToList();
        var selectTableFields = fieldList.Where(f => (string?)(f["form_control_type"]) == "select-table").ToList();
        var cascaderFields = fieldList.Where(f => (string?)(f["form_control_type"]) == "cascader").ToList();
        var enumFields = fieldList.Where(f => (string?)(f["select_data_source"]) == "enum").ToList();
        var computedFields = fieldList.Where(f => (string?)(f["field_category"]) == "Computed").ToList();
        foreach (var cf in computedFields)
        {
            var formula = (string?)cf["formula"];
            if (!string.IsNullOrEmpty(formula))
            {
                cf["computed_js_expr"] = global::System.Text.RegularExpressions.Regex.Replace(
                    formula, @"\[(\w+)\]", m => $"form.{ToCamelCase(m.Groups[1].Value)}");
            }
        }
        var aggregateFields = fieldList.Where(f => (string?)(f["field_category"]) == "Aggregate").ToList();
        foreach (var af in aggregateFields)
        {
            var childEntityId = (long?)af["aggregate_child_entity_id"];
            var childFieldName = (string?)af["aggregate_child_field_name"];
            if (childEntityId != null && !string.IsNullOrEmpty(childFieldName))
            {
                var relation = relations.FirstOrDefault(r => r.ChildEntityId == childEntityId.Value);
                if (relation != null)
                {
                    af["agg_child_entity_lower"] = ToCamelCase(relation.ChildEntityName);
                    af["agg_child_field_lower"] = ToCamelCase(childFieldName);
                }
            }
        }

        var computedDependencyMap = new Dictionary<string, List<Dictionary<string, string>>>();
        foreach (var cf in computedFields)
        {
            var formula = (string?)cf["formula"];
            if (string.IsNullOrEmpty(formula)) continue;
            var matches = global::System.Text.RegularExpressions.Regex.Matches(formula, @"\[(\w+)\]");
            var deps = new List<Dictionary<string, string>>();
            foreach (global::System.Text.RegularExpressions.Match m in matches)
            {
                var depName = m.Groups[1].Value;
                deps.Add(new Dictionary<string, string>
                {
                    ["name"] = depName,
                    ["name_lower"] = ToCamelCase(depName)
                });
            }
            computedDependencyMap[(string)cf["name"]!] = deps;
        }
        var fieldChangeTriggers = new Dictionary<string, List<string>>();
        foreach (var kv in computedDependencyMap)
        {
            foreach (var dep in kv.Value)
            {
                var depName = dep["name"];
                if (!fieldChangeTriggers.ContainsKey(depName))
                    fieldChangeTriggers[depName] = new List<string>();
                fieldChangeTriggers[depName].Add("calc" + kv.Key);
            }
        }

        foreach (var f in fieldList)
        {
            var fieldName = (string)f["name"]!;
            if (fieldChangeTriggers.TryGetValue(fieldName, out var triggers))
                f["change_triggers"] = triggers.Select(t => new Dictionary<string, object?> { ["func"] = t }).ToList();
            else
                f["change_triggers"] = new List<object>();
        }

        var permissionPrefix = $"{moduleName.ToLower()}:{entity.Name.ToLower()}";

        var scriptObj = new ScriptObject();
        scriptObj.Import(new Dictionary<string, object?>
        {
            ["entity"] = new Dictionary<string, object?>
            {
                ["name"] = entity.Name,
                ["name_lower"] = ToCamelCase(entity.Name),
                ["name_all_lower"] = CodeGenNaming.ToPathSegment(entity.Name),
                ["description"] = entity.Description,
                ["project_name"] = projectName,
                ["module_name"] = moduleName,
                ["module_name_lower"] = ToCamelCase(moduleName),
                ["module_name_all_lower"] = CodeGenNaming.ToPathSegment(moduleName),
                ["table_name"] = ResolveTableName(entity.Name, entity.TableName, entity.IsReadOnly),
                ["base_class_name"] = baseClassName,
                ["has_primary_key"] = entity.HasPrimaryKey,
                ["is_tree"] = entity.IsTree,
                ["is_read_only"] = entity.IsReadOnly,
                ["has_tenant"] = entity.HasTenant,
                ["has_data_permission"] = entity.HasDataPermission,
                ["has_audit"] = entity.HasAudit,
                ["has_soft_delete"] = entity.HasSoftDelete,
                ["generate_frontend"] = entity.GenerateFrontend,
                ["frontend_route"] = entity.FrontendRoute,
                ["interface_list"] = interfaceList,
                ["dto_interface_list"] = dtoInterfaceList,
                ["create_update_dto_interface_list"] = createUpdateDtoInterfaceList,
                ["fields"] = fieldList,
                ["one_to_many_relations"] = relationList,
                ["has_one_to_many"] = relations.Count > 0,
                ["owned_one_relations"] = ownedOneRelationList,
                ["has_owned_one"] = ownedOneRelationList.Count > 0,
                ["has_aggregate_relations"] = relations.Count > 0 || ownedOneRelationList.Count > 0,
                ["search_fields"] = searchFields,
                ["list_fields"] = listFields,
                ["add_fields"] = addFields,
                ["edit_fields"] = editFields,
                ["detail_fields"] = detailFields,
                ["multiple_fields"] = multipleFields,
                ["dict_fields"] = dictFields,
                ["select_table_fields"] = selectTableFields,
                ["cascader_fields"] = cascaderFields,
                ["enum_fields"] = enumFields,
                ["has_cascader"] = cascaderFields.Count > 0,
                ["computed_fields"] = computedFields,
                ["aggregate_fields"] = aggregateFields,
                ["computed_dependency_map"] = computedDependencyMap,
                ["field_change_triggers"] = fieldChangeTriggers,
                ["related_imports"] = relatedImports,
                ["remote_select_fields"] = remoteSelectFields,
                ["has_remote_select"] = remoteSelectFields.Count > 0,
                ["remote_db_variable"] = !entity.IsReadOnly &&
                    (entity.IsTree || relations.Count > 0 || ownedOneRelationList.Count > 0)
                    ? "_db"
                    : "_remoteDb",
                ["permission_prefix"] = permissionPrefix,
                ["split_mode"] = UseSplitScript,
            }
        });

        return scriptObj;
    }

    private List<Dictionary<string, object?>> BuildRemoteSelectFields(
        ModuleEntity entity,
        List<EntityField> fields,
        string projectName,
        string moduleName)
    {
        var result = new List<Dictionary<string, object?>>();
        foreach (var field in fields.Where(RemoteSelectDefinition.IsRemote))
        {
            if (string.IsNullOrWhiteSpace(field.RelatedEntityName))
                throw new InvalidOperationException($"Remote select field '{field.Name}' must select a related entity.");

            if (SystemReferenceEntityCatalog.TryGet(field.RelatedEntityName, out _))
            {
                throw new InvalidOperationException(
                    $"Remote select field '{field.Name}' references built-in entity '{field.RelatedEntityName}'. " +
                    "Generated batch label endpoints currently require a project entity; use a project entity or a dictionary.");
            }

            var source = _db.Queryable<ModuleEntity>()
                .Where(item => item.ProjectId == entity.ProjectId && item.Name == field.RelatedEntityName)
                .First();
            if (source == null)
                throw new InvalidOperationException($"Related entity '{field.RelatedEntityName}' does not exist.");
            var sourceModule = _db.Queryable<ProjectModule>()
                .Where(item => item.Id == source.ModuleId)
                .First();
            var sourceFields = _db.Queryable<EntityField>()
                .Where(item => item.ModuleEntityId == source.Id)
                .ToList();

            var definition = RemoteSelectDefinition.Parse(field);
            var currentFieldNames = fields
                .Select(item => item.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (definition.HasParent && !currentFieldNames.Contains(definition.ParentField))
                throw new InvalidOperationException($"Remote select field '{field.Name}' references missing local parent field '{definition.ParentField}'.");
            var valueField = string.IsNullOrWhiteSpace(field.RelatedEntityIdField) ? "Id" : field.RelatedEntityIdField.Trim();
            var displayFields = RemoteSelectDefinition.ParseDisplayFields(field.RelatedEntityDisplayFields);
            var labelField = displayFields.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(labelField))
                throw new InvalidOperationException($"Remote select field '{field.Name}' must configure a display field.");
            var valueMeta = sourceFields.FirstOrDefault(item => string.Equals(item.Name, valueField, StringComparison.OrdinalIgnoreCase));
            if (valueMeta == null && string.Equals(valueField, "Id", StringComparison.OrdinalIgnoreCase) && source.HasPrimaryKey)
                valueMeta = new EntityField { Name = "Id", DataType = "long", IsPrimaryKey = true };
            var labelMeta = sourceFields.FirstOrDefault(item => string.Equals(item.Name, labelField, StringComparison.OrdinalIgnoreCase));
            if (valueMeta == null || labelMeta == null)
                throw new InvalidOperationException($"Remote select field '{field.Name}' references missing source fields on '{source.Name}'.");
            var parentMeta = definition.HasParent
                ? sourceFields.FirstOrDefault(item => string.Equals(item.Name, definition.ParentValueField, StringComparison.OrdinalIgnoreCase))
                : null;
            if (definition.HasParent && parentMeta == null)
                throw new InvalidOperationException($"Remote select field '{field.Name}' references missing source parent value field '{definition.ParentValueField}'.");

            var sourceValueType = CSharpDataTypeNormalizer.Normalize(GetGenerationDataType(valueMeta)).TrimEnd('?');
            var sourceParentType = parentMeta == null
                ? "string"
                : CSharpDataTypeNormalizer.Normalize(GetGenerationDataType(parentMeta)).TrimEnd('?');
            result.Add(new Dictionary<string, object?>
            {
                ["name"] = field.Name,
                ["name_lower"] = ToCamelCase(field.Name),
                ["show_in_add_form"] = field.ShowInAddForm,
                ["show_in_edit_form"] = field.ShowInEditForm,
                ["is_multiple"] = field.IsMultiple,
                ["source_entity_name"] = source.Name,
                ["source_module_name"] = sourceModule?.ModuleName ?? moduleName,
                ["source_namespace"] = $"{projectName}.Domain.Entities.{sourceModule?.ModuleName ?? moduleName}.{source.Name}",
                ["source_value_field"] = valueMeta.Name,
                ["source_label_field"] = labelMeta.Name,
                ["source_value_type"] = sourceValueType,
                ["source_has_tenant"] = source.HasTenant,
                ["source_has_soft_delete"] = source.HasSoftDelete,
                ["source_parent_field"] = definition.ParentValueField,
                ["source_parent_type"] = sourceParentType,
                ["has_parent"] = definition.HasParent,
                ["options_method_name"] = $"Get{field.Name}OptionsAsync",
                ["labels_method_name"] = $"Get{field.Name}LabelsAsync",
                ["options_api_name"] = $"get{field.Name}Options",
                ["labels_api_name"] = $"get{field.Name}Labels",
                ["options_route"] = $"get{field.Name.ToLowerInvariant()}options",
                ["labels_route"] = $"get{field.Name.ToLowerInvariant()}labels",
            });
        }

        return result;
    }

    #endregion

    #region Code generation methods

    /// <summary>
    /// </summary>
    public async Task<string> GenerateEntityAutoAsync(long entityId, string projectName, string moduleName)
    {
        var (entity, fields, relations, entityRelations) = await LoadMetadataAsync(entityId);
        ValidateConstraints(entity, fields);

        var context = BuildTemplateContext(entity, fields, relations, projectName, moduleName, entityRelations);
        return await RenderTemplateAsync("EntityAutoTemplate.scriban", context);
    }

    /// <summary>
    /// </summary>
    public async Task<string> GenerateEntityAsync(long entityId, string projectName, string moduleName)
    {
        var (entity, fields, relations, entityRelations) = await LoadMetadataAsync(entityId);
        var context = BuildTemplateContext(entity, fields, relations, projectName, moduleName, entityRelations);
        return await RenderTemplateAsync("EntityTemplate.scriban", context);
    }

    /// <summary>
    /// </summary>
    public async Task<string> GenerateDtoAsync(long entityId, string projectName, string moduleName)
    {
        var (entity, fields, relations, entityRelations) = await LoadMetadataAsync(entityId);
        var context = BuildTemplateContext(entity, fields, relations, projectName, moduleName, entityRelations);
        return await RenderTemplateAsync("DtoTemplate.scriban", context);
    }

    /// <summary>
    /// </summary>
    public async Task<string> GenerateServiceInterfaceAsync(long entityId, string projectName, string moduleName)
    {
        var (entity, fields, relations, entityRelations) = await LoadMetadataAsync(entityId);
        var context = BuildTemplateContext(entity, fields, relations, projectName, moduleName, entityRelations);
        return await RenderTemplateAsync("ServiceInterfaceTemplate.scriban", context);
    }

    /// <summary>
    /// </summary>
    public async Task<string> GenerateServiceImplementationAsync(long entityId, string projectName, string moduleName)
    {
        var (entity, fields, relations, entityRelations) = await LoadMetadataAsync(entityId);
        var context = BuildTemplateContext(entity, fields, relations, projectName, moduleName, entityRelations);
        return await RenderTemplateAsync("ServiceTemplate.scriban", context);
    }

    /// <summary>
    /// </summary>
    public async Task<string> GenerateFrontendApiAsync(long entityId, string projectName, string moduleName)
    {
        var (entity, fields, relations, entityRelations) = await LoadMetadataAsync(entityId);
        var context = BuildTemplateContext(entity, fields, relations, projectName, moduleName, entityRelations);
        return await RenderTemplateAsync(Path.Combine("Frontend", "ApiTemplate.scriban"), context);
    }

    public static bool UseTemplateGenerator { get; set; } = true;
    public static bool UseSplitScript { get; set; } = true;
    public static bool UseJsonTemplate { get; set; } = true;

    #endregion

    #region Private methods

    /// <summary>
    /// </summary>
    private async Task<(ModuleEntity entity, List<EntityField> fields, List<OneToManyRelation> relations, List<EntityRelation> entityRelations)> LoadMetadataAsync(long entityId)
    {
        var entity = await _db.Queryable<ModuleEntity>()
            .Where(e => e.Id == entityId)
            .FirstAsync();

        if (entity == null)
            throw new Exception($"实体不存在: {entityId}");

        var fields = await _db.Queryable<EntityField>()
            .Where(f => f.ModuleEntityId == entityId)
            .OrderBy(f => f.OrderNum)
            .ToListAsync();

        var relations = await _db.Queryable<OneToManyRelation>()
            .Where(r => r.ModuleEntityId == entityId)
            .OrderBy(r => r.OrderNum)
            .ToListAsync();

        var entityRelations = new List<EntityRelation>();
        if (_db.DbMaintenance.IsAnyTable("sys_entity_relation", false))
        {
            entityRelations = await _db.Queryable<EntityRelation>()
                .Where(r => r.SourceEntityId == entityId)
                .OrderBy(r => r.OrderNum)
                .ToListAsync();
        }

        return (entity, fields, relations, entityRelations);
    }

    /// <summary>
    /// </summary>
    private async Task<string> RenderTemplateAsync(string templateName, ScriptObject context)
    {
        var templateFile = Path.Combine(_templatePath, templateName);

        if (!File.Exists(templateFile))
        {
            throw new Exception($"模板文件不存在: {templateFile}");
        }

        var templateContent = await File.ReadAllTextAsync(templateFile);
        var template = Template.Parse(templateContent);

        if (template.HasErrors)
        {
            var errors = string.Join("\n", template.Messages.Select(m => m.Message));
            throw new Exception($"模板 {templateName} 解析错误:\n{errors}");
        }

        var templateContext = new TemplateContext();
        templateContext.PushGlobal(context);

        return await template.RenderAsync(templateContext);
    }

    private static string ResolveTemplatePath()
    {
        var searchedPaths = new List<string>();
        foreach (var startPath in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() }.Distinct())
        {
            foreach (var candidate in GetTemplatePathCandidates(startPath))
            {
                if (Directory.Exists(candidate))
                    return candidate;

                searchedPaths.Add(candidate);
            }
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "CodeMaster.CodeGenerator", "Templates");
            if (Directory.Exists(candidate))
                return candidate;
            searchedPaths.Add(candidate);

            dir = dir.Parent;
        }

        var defaultPath = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "CodeMaster.CodeGenerator", "Templates"));
        searchedPaths.Add(defaultPath);

        throw new DirectoryNotFoundException(
            "Code generator templates directory not found. Searched: " +
            string.Join("; ", searchedPaths.Distinct()));
    }

    private static IEnumerable<string> GetTemplatePathCandidates(string startPath)
    {
        return new[]
        {
            Path.Combine(startPath, "CodeMaster.CodeGenerator", "Templates"),
            Path.Combine(startPath, "Templates", "CodeMaster.CodeGenerator", "Templates"),
            Path.Combine(startPath, "resources", "CodeMaster.CodeGenerator", "Templates"),
            Path.Combine(startPath, "resources", "Templates", "CodeMaster.CodeGenerator", "Templates")
        }.Select(Path.GetFullPath);
    }

    /// <summary>
    /// </summary>
    private static string ToCamelCase(string str)
    {
        if (string.IsNullOrEmpty(str))
            return str;
        return char.ToLowerInvariant(str[0]) + str[1..];
    }

    /// <summary>
    /// 把关系里保存的字段名还原成元数据里的规范属性名。
    /// <para>
    /// 生成代码是 <c>nameof({字段})</c>，而 C# 区分大小写。关系行里存的可能是列名、小写或带空格
    /// （模型常写 <c>id</c> / <c>projectid</c>，校验按大小写不敏感放行），原样输出就得到
    /// <c>nameof(id)</c> → <c>CS0103</c>，整个生成项目编译不过，连"迁移数据库"都跑不起来。
    /// </para>
    /// <para>
    /// 匹配不到字段时不猜：只有实体有主键且名字就是 id 才认定隐式主键，其余原样返回，
    /// 让问题继续暴露而不是被悄悄改写成另一个错误的名字。
    /// </para>
    /// </summary>
    private static string ResolveRelationFieldName(
        IEnumerable<EntityField> fields,
        string? value,
        bool hasPrimaryKey)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return hasPrimaryKey ? "Id" : string.Empty;

        var match = fields.FirstOrDefault(field =>
            string.Equals(field.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (match != null)
            return match.Name;

        return hasPrimaryKey && string.Equals(trimmed, "Id", StringComparison.OrdinalIgnoreCase)
            ? "Id"
            : trimmed;
    }

    private static string GetRelatedEntityIdField(EntityField field)
    {
        return string.IsNullOrWhiteSpace(field.RelatedEntityIdField)
            ? "Id"
            : field.RelatedEntityIdField.Trim();
    }

    private static string? NormalizeRegexPattern(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return null;

        pattern = pattern.Trim();
        try
        {
            _ = new global::System.Text.RegularExpressions.Regex(pattern);
            return pattern;
        }
        catch (ArgumentException ex)
        {
            throw new Exception($"Invalid regex pattern: {pattern}. {ex.Message}", ex);
        }
    }

    private static string? ToCSharpStringLiteral(string? value)
    {
        if (value == null)
            return null;

        return "@\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string? FormatDefaultValue(EntityField field)
    {
        if (string.IsNullOrWhiteSpace(field.DefaultValue))
            return null;

        var value = field.DefaultValue.Trim();
        if (!string.Equals(GetGenerationDataType(field), "string", StringComparison.OrdinalIgnoreCase))
            return value;

        if (value is "string.Empty" or "default" or "default!" or "null" ||
            IsCSharpStringLiteral(value) ||
            (value.Contains('(') && value.EndsWith(')')))
        {
            return value;
        }

        return ToCSharpStringLiteral(value);
    }

    private static bool IsCSharpStringLiteral(string value)
    {
        return value.EndsWith('"') &&
               (value.StartsWith('"') ||
                value.StartsWith("@\"") ||
                value.StartsWith("$\"") ||
                value.StartsWith("$@\"") ||
                value.StartsWith("@$\""));
    }

    /// <summary>
    /// </summary>
    private static string ToSnakeCase(string str)
    {
        if (string.IsNullOrEmpty(str))
            return str;

        var result = global::System.Text.RegularExpressions.Regex.Replace(
            str,
            "([A-Z]+)([A-Z][a-z])",
            "$1_$2");
        result = global::System.Text.RegularExpressions.Regex.Replace(
            result,
            "([a-z0-9])([A-Z])",
            "$1_$2");
        return result.ToLowerInvariant();
    }

    /// <summary>
    /// 解析实体的**物理**表名，写进 <c>[SugarTable]</c>。
    ///
    /// 生成项目的表由 EF 迁移创建：DbContext 会对 <c>ToTable(...)</c> 的名字再跑一遍
    /// 逐字符 snake_case（大写前补下划线），所以 <c>MaterialManagement_Supplier</c>
    /// 落库是 <c>material_management__supplier</c>（双下划线）。
    /// 而 SqlSugar 的 <c>EntityNameService</c> 对带 <c>[SugarTable]</c> 的实体**原样使用**，
    /// 不做任何转换 —— 于是两边名字不一致，所有业务接口报 `no such table`。
    ///
    /// 这里直接产出 EF 最终会用的那个名字，两边就对齐了；
    /// 全小写字符串再被 EF 转换一次也是幂等的。
    /// 视图实体在 DbContext 里被跳过（不转 snake），所以保持原样。
    /// </summary>
    public static string ResolveTableName(string entityName, string? configuredTableName, bool isView)
    {
        if (!string.IsNullOrWhiteSpace(configuredTableName))
        {
            var configured = configuredTableName.Trim();
            return isView ? configured : ToEfSnakeCase(configured);
        }

        var tableName = ToSnakeCase(entityName);
        return tableName.EndsWith("s", StringComparison.OrdinalIgnoreCase)
            ? tableName
            : tableName + "s";
    }

    /// <summary>
    /// 与生成项目 <c>CodeMasterDbContext.ToSnakeCase</c> 完全一致的逐字符转换：
    /// 每个大写字母前补一个下划线，再整体小写。已有下划线会保留，
    /// 因此 <c>MaterialManagement_Supplier</c> 得到 <c>material_management__supplier</c>。
    /// </summary>
    private static string ToEfSnakeCase(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var result = new global::System.Text.StringBuilder(input.Length + 8);
        result.Append(char.ToLowerInvariant(input[0]));
        for (var i = 1; i < input.Length; i++)
        {
            if (char.IsUpper(input[i]))
            {
                result.Append('_');
                result.Append(char.ToLowerInvariant(input[i]));
            }
            else
            {
                result.Append(input[i]);
            }
        }
        return result.ToString();
    }

    /// <summary>
    /// </summary>
    private static List<Dictionary<string, object?>> ParseDisplayFields(string? displayFieldsJson)
    {
        var result = new List<Dictionary<string, object?>>();
        if (string.IsNullOrEmpty(displayFieldsJson)) return result;

        try
        {
            var names = displayFieldsJson.Trim('[', ']').Split(',')
                .Select(s => s.Trim('"', ' '))
                .Where(s => !string.IsNullOrEmpty(s));
            foreach (var name in names)
            {
                result.Add(new Dictionary<string, object?>
                {
                    ["name"] = name,
                    ["name_lower"] = ToCamelCase(name)
                });
            }
        }
        catch { }
        return result;
    }

    /// <summary>
    /// </summary>
    private static string? GetFirstDisplayField(string? displayFieldsJson)
    {
        if (string.IsNullOrEmpty(displayFieldsJson))
            return null;

        try
        {
            var trimmed = displayFieldsJson.Trim('[', ']');
            var first = trimmed.Split(',').FirstOrDefault()?.Trim('"', ' ');
            return first != null ? ToCamelCase(first) : null;
        }
        catch
        {
            return null;
        }
    }

    #endregion
}

