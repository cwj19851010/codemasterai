using CodeMaster.Agent.Contracts;

namespace CodeMaster.Agent.Services;

/// <summary>
/// Deterministic fix-ups applied to a model-authored change set before it is validated or executed.
/// </summary>
/// <remarks>
/// Every repair here rewrites something the model got structurally wrong but whose correct shape is
/// unambiguous, so fixing it beats failing the task. Both entry points into a change set — the
/// standalone approval tool and the work-batch adapter — must run these, otherwise a repair only
/// half-exists: the Agent's planned tasks go through the batch adapter, so a repair wired only into
/// the tool never runs during a plan at all.
/// </remarks>
internal static class ProjectChangeSetIssueRepairs
{
    /// <summary>
    /// Turns a module the model addressed only by name into a real create or update.
    /// <para>
    /// Models routinely describe a module that does not exist yet as a
    /// <c>moduleUpdates</c> entry with <c>moduleId: 0</c>, then reference it by name from every
    /// entity. The rules can only accept a module update that targets a real id, and an entity may
    /// only reference an existing module or one proposed in <c>modules</c>, so the whole change set
    /// dies with "Module update target '0' does not exist" plus one "must reference an existing or
    /// proposed module" per entity. The intent is unambiguous — the name either belongs to an
    /// existing module or has to be created — so resolve it instead of failing.
    /// </para>
    /// </summary>
    public static List<string> ResolveIdlessModuleUpdates(
        ProjectChangeSetProposal proposal,
        IEnumerable<AiModuleBlueprintDto> existingModules)
    {
        var repairs = new List<string>();
        if (proposal.ModuleUpdates.Count == 0)
            return repairs;

        var existingByName = existingModules
            .GroupBy(module => module.ModuleName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var update in proposal.ModuleUpdates.Where(item => item.ModuleId <= 0).ToList())
        {
            var name = update.ModuleName?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                proposal.ModuleUpdates.Remove(update);
                repairs.Add("Dropped a module update that named neither a module id nor a module name.");
                continue;
            }

            if (existingByName.TryGetValue(name, out var existing))
            {
                update.ModuleId = existing.Id;
                repairs.Add($"Resolved the module update '{name}' to existing module id {existing.Id}.");
                continue;
            }

            proposal.ModuleUpdates.Remove(update);
            var sameNameModule = proposal.Modules.FirstOrDefault(module =>
                string.Equals(module.ModuleName.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (sameNameModule != null)
            {
                // Keep the title the update carried: the create entry may name the module only.
                if (string.IsNullOrWhiteSpace(sameNameModule.ModuleDescription) &&
                    !string.IsNullOrWhiteSpace(update.ModuleDescription))
                {
                    sameNameModule.ModuleDescription = update.ModuleDescription!.Trim();
                }

                repairs.Add($"Merged the module update '{name}' into the new module of the same name.");
                continue;
            }

            proposal.Modules.Add(new CreateModuleProposal
            {
                ModuleName = name,
                // A module without a title cannot be created; the technical name is the only
                // remaining human-readable label, and the user can rename it later.
                ModuleDescription = string.IsNullOrWhiteSpace(update.ModuleDescription)
                    ? name
                    : update.ModuleDescription!.Trim(),
                Icon = update.Icon,
                OrderNum = update.OrderNum ?? 0,
                RoutePath = update.RoutePath,
                Remark = update.Remark
            });
            repairs.Add($"Created module '{name}' because the change set addressed it with module id 0.");
        }

        return repairs;
    }

    /// <summary>
    /// Assigns the only possible module to entities that name none.
    /// <para>
    /// When the change set leaves <c>moduleId</c> at 0 and <c>moduleName</c> empty, the entity is
    /// rejected with "must reference an existing or proposed module". If the project plus the
    /// change set together expose exactly one module, that module is the only possible answer and
    /// the assignment cannot be wrong; with more than one candidate the ambiguity is left alone so
    /// the model still has to state its intent.
    /// </para>
    /// </summary>
    public static List<string> AssignSingleCandidateModule(
        ProjectChangeSetProposal proposal,
        IEnumerable<AiModuleBlueprintDto> existingModules)
    {
        var repairs = new List<string>();
        var candidates = existingModules
            .Select(module => (module.Id, Name: module.ModuleName))
            .Concat(proposal.Modules.Select(module => (0L, Name: module.ModuleName)))
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate.Name))
            .GroupBy(candidate => candidate.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        if (candidates.Count != 1)
            return repairs;

        var (moduleId, moduleName) = candidates[0];
        foreach (var entity in proposal.Entities.Where(item => item.ModuleId <= 0 && string.IsNullOrWhiteSpace(item.ModuleName)))
        {
            entity.ModuleId = moduleId;
            entity.ModuleName = moduleName.Trim();
            repairs.Add($"Assigned entity '{entity.Name}' to the only available module '{moduleName.Trim()}'.");
        }

        return repairs;
    }

    /// <summary>
    /// Forces the ownership and delete behaviour a generated one-to-many aggregate always requires.
    /// The rules only accept a child-table relation when it is <c>Owned</c> and cascades with
    /// <c>Delete</c>, because generated aggregates own their child rows. Models regularly emit
    /// <c>Reference</c>/<c>Restrict</c> for the same intent, which fails the whole relations stage
    /// with "must use Owned ownership".
    /// </summary>
    public static List<string> NormalizeOneToManyRelations(ProjectChangeSetProposal proposal)
    {
        var repairs = new List<string>();

        foreach (var entity in proposal.Entities)
            repairs.AddRange(Normalize(entity.Name, entity.Relations));
        foreach (var update in proposal.EntityUpdates)
        {
            var label = string.IsNullOrWhiteSpace(update.Name)
                ? update.EntityId.ToString()
                : update.Name!.Trim();
            repairs.AddRange(Normalize(label, update.NewRelations));
        }

        return repairs;

        static List<string> Normalize(string entityName, List<CreateEntityRelationProposal> relations)
        {
            var fixes = new List<string>();
            foreach (var relation in relations)
            {
                if (!string.Equals(relation.Cardinality, "OneToMany", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!string.Equals(relation.Ownership, "Owned", StringComparison.OrdinalIgnoreCase))
                {
                    relation.Ownership = "Owned";
                    fixes.Add($"Set ownership of '{entityName}.{relation.RelationName}' to Owned so it can be generated as a child-table relation.");
                }

                if (!string.Equals(relation.DeleteBehavior, "Delete", StringComparison.OrdinalIgnoreCase))
                {
                    relation.DeleteBehavior = "Delete";
                    fixes.Add($"Set delete behavior of '{entityName}.{relation.RelationName}' to Delete because generated one-to-many aggregates own their child rows.");
                }

                if (string.IsNullOrWhiteSpace(relation.SourceField))
                {
                    relation.SourceField = "Id";
                    fixes.Add($"Defaulted the source field of '{entityName}.{relation.RelationName}' to Id.");
                }
            }

            return fixes;
        }
    }

    /// <summary>
    /// Drops related-entity metadata the change set cannot resolve yet.
    /// A plan is split into per-module entity tasks, so a field or relation frequently points at an
    /// entity a later task owns. Creating that field aborts the whole task with "Related entity 'X'
    /// does not exist." and blocks every downstream stage. Relations are a dedicated stage of the
    /// plan, so dropping the unresolved link costs nothing: the column keeps its own shape and the
    /// relation stage re-establishes the link once both ends exist.
    /// </summary>
    public static List<string> DeferUnresolvedRelatedTargets(
        ProjectChangeSetProposal proposal,
        IEnumerable<string> existingEntityNames)
    {
        var hasFieldLinks = proposal.Entities.Any(entity => entity.Fields.Any(field =>
                                !string.IsNullOrWhiteSpace(field.RelatedEntityName))) ||
                            proposal.EntityUpdates.Any(update => update.NewFields.Any(field =>
                                !string.IsNullOrWhiteSpace(field.RelatedEntityName)));
        var hasRelations = proposal.Entities.Any(entity => entity.Relations.Count > 0) ||
                           proposal.EntityUpdates.Any(update => update.NewRelations.Count > 0);
        if (!hasFieldLinks && !hasRelations)
            return new List<string>();

        var known = new HashSet<string>(existingEntityNames, StringComparer.OrdinalIgnoreCase);
        foreach (var update in proposal.EntityUpdates.Where(item => !string.IsNullOrWhiteSpace(item.Name)))
            known.Add(update.Name!.Trim());

        // Relations are applied after every entity of the change set has been created, so they may
        // point at any entity the change set itself creates. Fields are bound while their entity is
        // being created, so they may only point at what already exists: entities of this change set
        // that come later in the creation order are not in the database yet and fail with
        // "Related entity 'X' does not exist.".
        var allProposed = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
        foreach (var entity in proposal.Entities)
            allProposed.Add(entity.Name.Trim());

        var availableNow = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
        var repairs = new List<string>();

        foreach (var entity in proposal.Entities)
        {
            repairs.AddRange(DeferFieldLinks(entity.Name, entity.Fields, availableNow));
            repairs.AddRange(DeferRelations(entity.Name, entity.Relations, allProposed));
            availableNow.Add(entity.Name.Trim());
        }
        foreach (var update in proposal.EntityUpdates)
        {
            var label = string.IsNullOrWhiteSpace(update.Name)
                ? update.EntityId.ToString()
                : update.Name!.Trim();
            repairs.AddRange(DeferFieldLinks(label, update.NewFields, known));
            repairs.AddRange(DeferRelations(label, update.NewRelations, allProposed));
        }

        return repairs;
    }

    private static List<string> DeferFieldLinks(
        string entityName,
        List<CreateEntityFieldProposal> fields,
        IReadOnlySet<string> knownEntityNames)
    {
        var repairs = new List<string>();
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field.RelatedEntityName))
                continue;
            if (knownEntityNames.Contains(field.RelatedEntityName.Trim()))
                continue;

            var target = field.RelatedEntityName.Trim();
            field.RelatedEntityName = null;
            field.RelatedEntityIdField = null;
            field.RelatedEntityDisplayFields = null;
            // A plain select is not a safe landing spot: with SelectDataSource "api" it still
            // validates the related entity, and without it the rules demand static option data.
            // Fall all the way back to an input, which carries no such requirement — the dedicated
            // field-control stage of the plan picks the real control once both ends exist.
            field.SelectDataSource = null;
            field.SelectOptions = null;
            field.IsMultiple = false;
            field.FormControlType = "input";

            repairs.Add(
                $"Deferred the '{field.Name}' link to '{target}' on {entityName}: '{target}' is not available yet, so the control fell back to a plain input until the field-control stage restores it.");
        }

        return repairs;
    }

    private static List<string> DeferRelations(
        string entityName,
        List<CreateEntityRelationProposal> relations,
        IReadOnlySet<string> knownEntityNames)
    {
        var repairs = new List<string>();
        var removed = relations.RemoveAll(relation =>
            relation.TargetEntityId <= 0 &&
            !string.IsNullOrWhiteSpace(relation.TargetEntityName) &&
            !knownEntityNames.Contains(relation.TargetEntityName!.Trim()));
        if (removed > 0)
        {
            repairs.Add(
                $"Deferred {removed} relation(s) on {entityName} whose target entity is created by another task; the relation stage re-creates them.");
        }

        return repairs;
    }

    /// <summary>
    /// When an entity claims <c>HasPrimaryKey=true</c> but none of its fields are flagged as the
    /// primary key, and a field named <c>Id</c> exists, mark that field as the key. The rest of
    /// the pipeline already assumes this implicit key (the change-set rules' field map synthesises
    /// an <c>Id</c> primary key for exactly this shape). Making it explicit keeps the stored
    /// proposal self-consistent.
    /// <para>
    /// The implicit key is a <c>long</c>, so the field's type is normalised too. Leaving a promoted
    /// <c>Id</c> as <c>string</c> would make every foreign key pointing at it look mismatched, and
    /// the FK repair would then "align" those keys to string — the opposite of the intent.
    /// </para>
    /// </summary>
    public static List<string> RepairImplicitPrimaryKeys(ProjectChangeSetProposal proposal)
    {
        var repairs = new List<string>();

        foreach (var entity in proposal.Entities)
        {
            if (!entity.HasPrimaryKey)
                continue;
            if (entity.Fields.Any(field => field.IsPrimaryKey))
                continue;

            var idField = entity.Fields.FirstOrDefault(field =>
                string.Equals(field.Name, "Id", StringComparison.OrdinalIgnoreCase));
            if (idField == null)
                continue;

            idField.IsPrimaryKey = true;
            idField.DataType = "long";
            idField.MaxLength = null;
            repairs.Add(
                $"Marked {entity.Name}.{idField.Name} as the long primary key; the entity declares a primary key but no field was flagged as one.");
        }

        return repairs;
    }

    /// <summary>
    /// Aligns every foreign-key field's C# type with the primary key it references.
    /// <para>
    /// Models routinely omit <c>dataType</c> on foreign-key fields. The proposal contract defaults
    /// it to <c>string</c>, while CodeMaster's primary keys are <c>long</c>, so the change set is
    /// rejected with "field types do not match: ProjectId (string) and Id (long)". The intended
    /// type is unambiguous — an FK must have the same scalar type as the key it points at — so
    /// rewrite it instead of failing the whole change set. When the FK lives on an entity that
    /// already exists, the rewrite is expressed as an entity update so the stored definition is
    /// changed through the normal path rather than edited in place.
    /// </para>
    /// </summary>
    public static List<string> AlignForeignKeyFieldTypes(
        ProjectChangeSetProposal proposal,
        IEnumerable<AiEntityBlueprintDto> existingEntities)
    {
        var repairs = new List<string>();
        var existing = existingEntities.ToList();
        var existingById = existing.GroupBy(entity => entity.Id).ToDictionary(group => group.Key, group => group.First());
        var existingByName = existing
            .GroupBy(entity => entity.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var createdByName = proposal.Entities
            .Where(entity => !string.IsNullOrWhiteSpace(entity.Name))
            .GroupBy(entity => entity.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        RelationEntityLookup CreatedLookup(CreateEntityProposal entity)
        {
            var hasFlaggedPrimaryKey = entity.Fields.Any(field => field.IsPrimaryKey);
            return new RelationEntityLookup
            {
                Name = entity.Name,
                FindField = name => FindCreatedField(entity, name, hasFlaggedPrimaryKey)
            };
        }

        RelationEntityLookup ExistingLookup(AiEntityBlueprintDto entity)
        {
            var hasFlaggedPrimaryKey = entity.Fields.Any(field => field.IsPrimaryKey);
            // An existing entity can only be retyped through an entity update, so the FK that lives
            // on one is fixed by writing that update — never by editing the stored definition.
            return new RelationEntityLookup
            {
                Name = entity.Name,
                FindField = name => FindExistingField(
                    entity, name, hasFlaggedPrimaryKey, RewriteFor(entity))
            };
        }

        Action<AiFieldBlueprintDto, string>? RewriteFor(AiEntityBlueprintDto entity)
        {
            // A deleted entity is about to disappear; retyping its columns would be pointless noise.
            if (proposal.DeleteEntityIds.Contains(entity.Id))
                return null;

            return (field, dataType) =>
            {
                var update = proposal.EntityUpdates.FirstOrDefault(item => item.EntityId == entity.Id);
                if (update == null)
                {
                    update = new UpdateEntityProposal { EntityId = entity.Id };
                    proposal.EntityUpdates.Add(update);
                }

                var fieldUpdate = update.UpdatedFields.FirstOrDefault(item => item.FieldId == field.Id)
                                  ?? AddFieldUpdate(update, field.Id);
                fieldUpdate.DataType = dataType;
                fieldUpdate.ClearMaxLength = true;
            };
        }

        RelationEntityLookup UpdateLookup(UpdateEntityProposal update)
        {
            existingById.TryGetValue(update.EntityId, out var current);
            var hasPrimaryKey = update.HasPrimaryKey ?? current?.HasPrimaryKey ?? true;
            var hasFlaggedPrimaryKey = UpdateHasFlaggedPrimaryKey(update, current);
            return new RelationEntityLookup
            {
                Name = string.IsNullOrWhiteSpace(update.Name)
                    ? current?.Name ?? update.EntityId.ToString()
                    : update.Name.Trim(),
                FindField = name => FindUpdatedField(update, current, hasPrimaryKey, hasFlaggedPrimaryKey, name)
            };
        }

        RelationEntityLookup? ResolveTarget(CreateEntityRelationProposal relation)
        {
            if (relation.TargetEntityId > 0 && existingById.TryGetValue(relation.TargetEntityId, out var byId))
                return ExistingLookup(byId);
            if (string.IsNullOrWhiteSpace(relation.TargetEntityName))
                return null;

            var name = relation.TargetEntityName.Trim();
            if (existingByName.TryGetValue(name, out var byName))
                return ExistingLookup(byName);
            return createdByName.TryGetValue(name, out var created) ? CreatedLookup(created) : null;
        }

        List<string> Align(
            RelationEntityLookup source,
            RelationEntityLookup? target,
            CreateEntityRelationProposal relation)
        {
            var fixes = new List<string>();
            if (target == null)
                return fixes;

            var cardinality = relation.Cardinality?.Trim() ?? string.Empty;
            var ownership = relation.Ownership?.Trim() ?? string.Empty;
            var owned = string.Equals(ownership, "Owned", StringComparison.OrdinalIgnoreCase);
            var manyToOne = string.Equals(cardinality, "ManyToOne", StringComparison.OrdinalIgnoreCase);
            var oneToMany = string.Equals(cardinality, "OneToMany", StringComparison.OrdinalIgnoreCase);
            var oneToOne = string.Equals(cardinality, "OneToOne", StringComparison.OrdinalIgnoreCase);
            if (!manyToOne && !oneToMany && !oneToOne)
                return fixes;

            // ManyToOne and reference OneToOne keep the FK on the declaring entity.
            // OneToMany and owned OneToOne keep it on the target (child) entity.
            var foreignKeyOnSource = manyToOne || (oneToOne && !owned);
            var foreignKeyName = foreignKeyOnSource ? relation.SourceField : relation.TargetField;
            var primaryKeyName = foreignKeyOnSource ? relation.TargetField : relation.SourceField;
            var foreignKeyEntity = foreignKeyOnSource ? source : target;
            var primaryKeyEntity = foreignKeyOnSource ? target : source;

            var foreignKey = foreignKeyEntity.FindField(foreignKeyName);
            var primaryKey = primaryKeyEntity.FindField(primaryKeyName);
            if (foreignKey?.SetDataType == null || primaryKey == null)
                return fixes;
            if (foreignKey.IsPrimaryKey)
                return fixes;
            // An unnamed key type is not evidence of anything; leave the field as the model wrote it.
            if (string.IsNullOrWhiteSpace(primaryKey.DataType))
                return fixes;
            if (string.Equals(NormalizeDataType(foreignKey.DataType), NormalizeDataType(primaryKey.DataType),
                    StringComparison.OrdinalIgnoreCase))
                return fixes;

            var previousType = foreignKey.DataType;
            foreignKey.SetDataType(primaryKey.DataType);
            foreignKey.ClearLength?.Invoke();
            fixes.Add(
                $"Aligned {foreignKeyEntity.Name}.{foreignKey.Name} type from '{previousType}' to '{primaryKey.DataType}' to match {primaryKeyEntity.Name}.{primaryKey.Name}.");
            return fixes;
        }

        foreach (var entity in proposal.Entities)
        {
            var source = CreatedLookup(entity);
            foreach (var relation in entity.Relations)
                repairs.AddRange(Align(source, ResolveTarget(relation), relation));
        }

        foreach (var update in proposal.EntityUpdates)
        {
            var source = UpdateLookup(update);
            foreach (var relation in update.NewRelations)
                repairs.AddRange(Align(source, ResolveTarget(relation), relation));
        }

        return repairs;
    }

    private static RelationFieldSlot? FindCreatedField(
        CreateEntityProposal entity,
        string? name,
        bool hasFlaggedPrimaryKey)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var trimmed = name.Trim();
        var field = entity.Fields.FirstOrDefault(item =>
            string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (field != null)
        {
            return new RelationFieldSlot
            {
                Name = field.Name,
                DataType = field.DataType,
                IsPrimaryKey = field.IsPrimaryKey,
                SetDataType = value => field.DataType = value,
                ClearLength = () => field.MaxLength = null
            };
        }

        return IsImplicitPrimaryKey(trimmed, entity.HasPrimaryKey, hasFlaggedPrimaryKey)
            ? new RelationFieldSlot { Name = "Id", DataType = "long", IsPrimaryKey = true }
            : null;
    }

    private static RelationFieldSlot? FindExistingField(
        AiEntityBlueprintDto entity,
        string? name,
        bool hasFlaggedPrimaryKey,
        Action<AiFieldBlueprintDto, string>? rewrite)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var trimmed = name.Trim();
        var field = entity.Fields.FirstOrDefault(item =>
            string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (field == null)
        {
            return IsImplicitPrimaryKey(trimmed, entity.HasPrimaryKey, hasFlaggedPrimaryKey)
                ? new RelationFieldSlot { Name = "Id", DataType = "long", IsPrimaryKey = true }
                : null;
        }

        // The change-set rules force an unflagged Id field to the implicit long primary key.
        if (!field.IsPrimaryKey && IsImplicitPrimaryKey(field.Name, entity.HasPrimaryKey, hasFlaggedPrimaryKey))
            return new RelationFieldSlot { Name = field.Name, DataType = "long", IsPrimaryKey = true };

        return new RelationFieldSlot
        {
            Name = field.Name,
            DataType = field.DataType,
            IsPrimaryKey = field.IsPrimaryKey,
            SetDataType = rewrite == null ? null : value => rewrite(field, value)
        };
    }

    private static RelationFieldSlot? FindUpdatedField(
        UpdateEntityProposal update,
        AiEntityBlueprintDto? current,
        bool hasPrimaryKey,
        bool hasFlaggedPrimaryKey,
        string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var trimmed = name.Trim();
        var newField = update.NewFields.FirstOrDefault(item =>
            string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (newField != null)
        {
            return new RelationFieldSlot
            {
                Name = newField.Name,
                DataType = newField.DataType,
                IsPrimaryKey = newField.IsPrimaryKey,
                SetDataType = value => newField.DataType = value,
                ClearLength = () => newField.MaxLength = null
            };
        }

        var existingField = current?.Fields.FirstOrDefault(item =>
            string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (existingField != null)
        {
            if (!existingField.IsPrimaryKey &&
                IsImplicitPrimaryKey(existingField.Name, hasPrimaryKey, hasFlaggedPrimaryKey))
                return new RelationFieldSlot { Name = existingField.Name, DataType = "long", IsPrimaryKey = true };

            var fieldUpdate = update.UpdatedFields.FirstOrDefault(item => item.FieldId == existingField.Id);
            return new RelationFieldSlot
            {
                Name = existingField.Name,
                DataType = string.IsNullOrWhiteSpace(fieldUpdate?.DataType)
                    ? existingField.DataType
                    : fieldUpdate.DataType!,
                IsPrimaryKey = fieldUpdate?.IsPrimaryKey ?? existingField.IsPrimaryKey,
                SetDataType = value =>
                {
                    fieldUpdate ??= AddFieldUpdate(update, existingField.Id);
                    fieldUpdate.DataType = value;
                    fieldUpdate.ClearMaxLength = true;
                }
            };
        }

        var namedUpdate = update.UpdatedFields.FirstOrDefault(item =>
            !string.IsNullOrWhiteSpace(item.Name) &&
            string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (namedUpdate != null)
        {
            return new RelationFieldSlot
            {
                Name = namedUpdate.Name!,
                DataType = namedUpdate.DataType ?? string.Empty,
                IsPrimaryKey = namedUpdate.IsPrimaryKey ?? false,
                SetDataType = value => namedUpdate.DataType = value,
                ClearLength = () => namedUpdate.ClearMaxLength = true
            };
        }

        return IsImplicitPrimaryKey(trimmed, hasPrimaryKey, hasFlaggedPrimaryKey)
            ? new RelationFieldSlot { Name = "Id", DataType = "long", IsPrimaryKey = true }
            : null;
    }

    private static UpdateEntityFieldProposal AddFieldUpdate(UpdateEntityProposal update, long fieldId)
    {
        var fieldUpdate = new UpdateEntityFieldProposal { FieldId = fieldId };
        update.UpdatedFields.Add(fieldUpdate);
        return fieldUpdate;
    }

    /// <summary>
    /// Mirrors how the change-set rules build an updated entity's field list: surviving fields with
    /// their field-level overrides applied, plus the newly added ones.
    /// </summary>
    private static bool UpdateHasFlaggedPrimaryKey(UpdateEntityProposal update, AiEntityBlueprintDto? current)
    {
        var flagged = false;
        if (current != null)
        {
            foreach (var field in current.Fields.Where(field => !update.DeletedFieldIds.Contains(field.Id)))
            {
                var fieldUpdate = update.UpdatedFields.FirstOrDefault(item => item.FieldId == field.Id);
                if (fieldUpdate?.IsPrimaryKey ?? field.IsPrimaryKey)
                {
                    flagged = true;
                    break;
                }
            }
        }

        return flagged || update.NewFields.Any(field => field.IsPrimaryKey);
    }

    private static bool IsImplicitPrimaryKey(string name, bool hasPrimaryKey, bool hasFlaggedPrimaryKey) =>
        hasPrimaryKey && !hasFlaggedPrimaryKey && string.Equals(name, "Id", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeDataType(string? dataType) =>
        (dataType ?? string.Empty).Trim().TrimEnd('?').ToLowerInvariant();

    private sealed class RelationEntityLookup
    {
        public string Name { get; init; } = string.Empty;
        public Func<string?, RelationFieldSlot?> FindField { get; init; } = _ => null;
    }

    private sealed class RelationFieldSlot
    {
        public string Name { get; init; } = string.Empty;
        public string DataType { get; init; } = string.Empty;
        public bool IsPrimaryKey { get; init; }
        public Action<string>? SetDataType { get; init; }
        public Action? ClearLength { get; init; }
    }
}
