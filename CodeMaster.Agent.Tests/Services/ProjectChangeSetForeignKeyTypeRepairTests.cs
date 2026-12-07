using CodeMaster.Agent.Contracts;
using CodeMaster.Agent.Services;

namespace CodeMaster.Agent.Tests.Services;

/// <summary>
/// Models routinely omit <c>dataType</c> on foreign-key fields, and the proposal contract defaults
/// it to <c>string</c>. Every CodeMaster primary key is <c>long</c>, so a change set built that way
/// used to be rejected wholesale with "field types do not match: ProjectId (string) and Id (long)" —
/// sixteen of those in one real run. The FK type is never ambiguous, so the repair derives it from
/// the key it points at instead of failing the plan.
/// </summary>
public sealed class ProjectChangeSetForeignKeyTypeRepairTests
{
    private static CreateEntityFieldProposal Field(
        string name,
        string dataType = "string",
        bool isPrimaryKey = false,
        int? maxLength = null)
        => new()
        {
            Name = name,
            Description = name,
            DataType = dataType,
            IsPrimaryKey = isPrimaryKey,
            MaxLength = maxLength,
            FormControlType = "input"
        };

    private static CreateEntityProposal Entity(string name, params CreateEntityFieldProposal[] fields)
        => new()
        {
            Name = name,
            Description = name,
            HasPrimaryKey = true,
            Fields = fields.ToList()
        };

    private static CreateEntityRelationProposal Relation(
        string relationName,
        string targetEntityName,
        string sourceField,
        string targetField,
        string cardinality,
        string ownership,
        string deleteBehavior)
        => new()
        {
            RelationName = relationName,
            TargetEntityName = targetEntityName,
            SourceField = sourceField,
            TargetField = targetField,
            Cardinality = cardinality,
            Ownership = ownership,
            DeleteBehavior = deleteBehavior
        };

    private static ProjectChangeSetProposal Proposal(params CreateEntityProposal[] entities)
        => new() { Summary = "test", Entities = entities.ToList() };

    [Fact]
    public void Aligns_a_many_to_one_foreign_key_on_the_declaring_entity()
    {
        // The reported failure: Relation 'PurchaseContract.采购合同-所属工程'
        // field types do not match: ProjectId (string) and Id (long).
        var projectId = Field("ProjectId", maxLength: 50);
        var contract = Entity(
            "PurchaseContract",
            Field("Id", "long", isPrimaryKey: true),
            projectId,
            Field("ContractNo"));
        contract.Relations.Add(Relation(
            "采购合同-所属工程", "EngineeringProject", "ProjectId", "Id",
            "ManyToOne", "Reference", "Restrict"));
        var proposal = Proposal(
            contract,
            Entity("EngineeringProject", Field("Id", "long", isPrimaryKey: true), Field("Name")));

        var repairs = ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []);

        Assert.Equal("long", projectId.DataType);
        Assert.Null(projectId.MaxLength);
        Assert.Single(repairs);
        Assert.Contains("PurchaseContract.ProjectId", repairs[0], StringComparison.Ordinal);
        Assert.Contains("EngineeringProject.Id", repairs[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Aligns_a_one_to_many_foreign_key_on_the_child_entity()
    {
        // Relation 'PaymentBill.付款对账单-付款明细' field types do not match:
        // Id (long) and BillId (string). The FK lives on the child, not the declaring entity.
        var billId = Field("BillId", maxLength: 50);
        var bill = Entity("PaymentBill", Field("Id", "long", isPrimaryKey: true), Field("BillNo"));
        bill.Relations.Add(Relation(
            "付款对账单-付款明细", "PaymentBillDetail", "Id", "BillId",
            "OneToMany", "Owned", "Delete"));
        var proposal = Proposal(
            bill,
            Entity("PaymentBillDetail", billId, Field("Amount", "decimal")));

        var repairs = ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []);

        Assert.Equal("long", billId.DataType);
        Assert.Null(billId.MaxLength);
        Assert.Single(repairs);
        Assert.Contains("PaymentBillDetail.BillId", repairs[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Aligns_an_owned_one_to_one_foreign_key_on_the_child_entity()
    {
        var profileId = Field("EmployeeId");
        var employee = Entity("Employee", Field("Id", "long", isPrimaryKey: true), Field("Name"));
        employee.Relations.Add(Relation(
            "Profile", "EmployeeProfile", "Id", "EmployeeId",
            "OneToOne", "Owned", "Delete"));
        var proposal = Proposal(employee, Entity("EmployeeProfile", profileId, Field("Bio", "text")));

        ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []);

        Assert.Equal("long", profileId.DataType);
    }

    [Fact]
    public void Aligns_a_reference_one_to_one_foreign_key_on_the_declaring_entity()
    {
        var accountId = Field("AccountId");
        var employee = Entity("Employee", Field("Id", "long", isPrimaryKey: true), accountId);
        employee.Relations.Add(Relation(
            "Account", "Account", "AccountId", "Id",
            "OneToOne", "Reference", "Restrict"));
        var proposal = Proposal(employee, Entity("Account", Field("Id", "long", isPrimaryKey: true)));

        ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []);

        Assert.Equal("long", accountId.DataType);
    }

    [Fact]
    public void Aligns_against_the_implicit_primary_key_of_an_existing_entity()
    {
        // Existing entities frequently declare no Id field: the rules synthesise a long one.
        var projectId = Field("ProjectId");
        var contract = Entity("PurchaseContract", Field("Id", "long", isPrimaryKey: true), projectId);
        contract.Relations.Add(Relation(
            "Project", "EngineeringProject", "ProjectId", "Id",
            "ManyToOne", "Reference", "Restrict"));
        var proposal = Proposal(contract);

        var existingProject = new AiEntityBlueprintDto
        {
            Id = 20,
            Name = "EngineeringProject",
            Description = "Engineering project",
            HasPrimaryKey = true,
            Fields = { new AiFieldBlueprintDto { Id = 21, Name = "Name", Description = "Name", DataType = "string" } }
        };

        var repairs = ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, [existingProject]);

        Assert.Equal("long", projectId.DataType);
        Assert.Single(repairs);
    }

    [Fact]
    public void Leaves_a_matching_foreign_key_untouched()
    {
        var projectId = Field("ProjectId", "long");
        var contract = Entity("PurchaseContract", Field("Id", "long", isPrimaryKey: true), projectId);
        contract.Relations.Add(Relation(
            "Project", "EngineeringProject", "ProjectId", "Id",
            "ManyToOne", "Reference", "Restrict"));
        var proposal = Proposal(
            contract,
            Entity("EngineeringProject", Field("Id", "long", isPrimaryKey: true)));

        Assert.Empty(ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []));
        Assert.Equal("long", projectId.DataType);
    }

    [Fact]
    public void Does_not_rewrite_a_foreign_key_that_is_itself_the_primary_key()
    {
        // A shared-primary-key relation: rewriting the key would change the entity's identity.
        var billId = Field("BillId", isPrimaryKey: true);
        var bill = Entity("PaymentBill", Field("Id", "long", isPrimaryKey: true));
        bill.Relations.Add(Relation(
            "Detail", "PaymentBillDetail", "Id", "BillId",
            "OneToMany", "Owned", "Delete"));
        var proposal = Proposal(bill, Entity("PaymentBillDetail", billId));

        Assert.Empty(ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []));
        Assert.Equal("string", billId.DataType);
    }

    [Fact]
    public void Skips_relations_whose_target_cannot_be_resolved()
    {
        var projectId = Field("ProjectId");
        var contract = Entity("PurchaseContract", Field("Id", "long", isPrimaryKey: true), projectId);
        contract.Relations.Add(Relation(
            "Project", "EngineeringProject", "ProjectId", "Id",
            "ManyToOne", "Reference", "Restrict"));
        var proposal = Proposal(contract);

        Assert.Empty(ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []));
        Assert.Equal("string", projectId.DataType);
    }

    [Fact]
    public void Aligns_a_foreign_key_added_through_an_entity_update()
    {
        var proposal = new ProjectChangeSetProposal
        {
            Summary = "test",
            EntityUpdates =
            {
                new UpdateEntityProposal
                {
                    EntityId = 30,
                    NewRelations =
                    {
                        Relation("Project", "EngineeringProject", "ProjectId", "Id",
                            "ManyToOne", "Reference", "Restrict")
                    }
                }
            }
        };
        var existingContract = new AiEntityBlueprintDto
        {
            Id = 30,
            Name = "PurchaseContract",
            Description = "Purchase contract",
            HasPrimaryKey = true,
            Fields =
            {
                new AiFieldBlueprintDto { Id = 31, Name = "Id", Description = "Id", DataType = "long", IsPrimaryKey = true },
                new AiFieldBlueprintDto { Id = 32, Name = "ProjectId", Description = "Project", DataType = "string", MaxLength = 50 }
            }
        };
        var existingProject = new AiEntityBlueprintDto
        {
            Id = 20,
            Name = "EngineeringProject",
            Description = "Engineering project",
            HasPrimaryKey = true,
            Fields =
            {
                new AiFieldBlueprintDto { Id = 21, Name = "Id", Description = "Id", DataType = "long", IsPrimaryKey = true }
            }
        };

        var repairs = ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(
            proposal,
            [existingContract, existingProject]);

        var fieldUpdate = Assert.Single(proposal.EntityUpdates[0].UpdatedFields);
        Assert.Equal(32, fieldUpdate.FieldId);
        Assert.Equal("long", fieldUpdate.DataType);
        Assert.True(fieldUpdate.ClearMaxLength);
        Assert.Single(repairs);
    }

    [Fact]
    public void Aligns_a_foreign_key_that_lives_on_an_existing_entity()
    {
        // Both sides already exist: the child's column can only be retyped through an entity update,
        // which the repair writes itself rather than leaving the change set invalid.
        var bill = Entity("PaymentBill", Field("Id", "long", isPrimaryKey: true));
        bill.Relations.Add(Relation(
            "Detail", "PaymentBillDetail", "Id", "BillId",
            "OneToMany", "Owned", "Delete"));
        var proposal = Proposal(bill);
        var existingChild = new AiEntityBlueprintDto
        {
            Id = 40,
            Name = "PaymentBillDetail",
            Description = "Payment bill detail",
            HasPrimaryKey = true,
            IsChildTable = true,
            Fields =
            {
                new AiFieldBlueprintDto { Id = 41, Name = "Id", Description = "Id", DataType = "long", IsPrimaryKey = true },
                new AiFieldBlueprintDto { Id = 42, Name = "BillId", Description = "Bill", DataType = "string", MaxLength = 50 }
            }
        };

        var repairs = ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, [existingChild]);

        var update = Assert.Single(proposal.EntityUpdates);
        Assert.Equal(40, update.EntityId);
        var fieldUpdate = Assert.Single(update.UpdatedFields);
        Assert.Equal(42, fieldUpdate.FieldId);
        Assert.Equal("long", fieldUpdate.DataType);
        Assert.True(fieldUpdate.ClearMaxLength);
        Assert.Single(repairs);
    }

    [Fact]
    public void Does_not_retype_an_entity_the_same_change_set_deletes()
    {
        var bill = Entity("PaymentBill", Field("Id", "long", isPrimaryKey: true));
        bill.Relations.Add(Relation(
            "Detail", "PaymentBillDetail", "Id", "BillId",
            "OneToMany", "Owned", "Delete"));
        var proposal = Proposal(bill);
        proposal.DeleteEntityIds.Add(40);
        var existingChild = new AiEntityBlueprintDto
        {
            Id = 40,
            Name = "PaymentBillDetail",
            Description = "Payment bill detail",
            HasPrimaryKey = true,
            Fields =
            {
                new AiFieldBlueprintDto { Id = 41, Name = "Id", Description = "Id", DataType = "long", IsPrimaryKey = true },
                new AiFieldBlueprintDto { Id = 42, Name = "BillId", Description = "Bill", DataType = "string" }
            }
        };

        Assert.Empty(ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, [existingChild]));
        Assert.Empty(proposal.EntityUpdates);
    }

    [Fact]
    public void A_promoted_primary_key_does_not_downgrade_foreign_keys_to_string()
    {
        // The two repairs run back to back: the key promotion must land on long first, otherwise
        // the alignment would faithfully "fix" every FK to point at a string key.
        var parentId = Field("Id");
        var parent = Entity("PaymentBill", parentId);
        var childBillId = Field("BillId");
        var child = Entity("PaymentBillDetail", childBillId);
        child.Relations.Add(Relation(
            "Bill", "PaymentBill", "BillId", "Id",
            "ManyToOne", "Reference", "Restrict"));
        var proposal = Proposal(parent, child);

        ProjectChangeSetIssueRepairs.RepairImplicitPrimaryKeys(proposal);
        var repairs = ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []);

        Assert.Equal("long", parentId.DataType);
        Assert.Equal("long", childBillId.DataType);
        Assert.Single(repairs);
    }

    [Fact]
    public void Is_idempotent()
    {
        var billId = Field("BillId");
        var bill = Entity("PaymentBill", Field("Id", "long", isPrimaryKey: true));
        bill.Relations.Add(Relation(
            "Detail", "PaymentBillDetail", "Id", "BillId",
            "OneToMany", "Owned", "Delete"));
        var proposal = Proposal(bill, Entity("PaymentBillDetail", billId));

        Assert.Single(ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []));
        Assert.Empty(ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []));
    }

    [Fact]
    public void Repaired_change_set_passes_relation_validation()
    {
        var proposal = new ProjectChangeSetProposal
        {
            Summary = "Create order aggregate",
            Modules = { new CreateModuleProposal { ModuleName = "OrderManagement", ModuleDescription = "Order management" } },
            Entities =
            {
                new CreateEntityProposal
                {
                    ModuleName = "OrderManagement",
                    Name = "Order",
                    Description = "Order",
                    Fields = { Field("OrderNo") },
                    Relations =
                    {
                        Relation("Items", "OrderItem", "Id", "OrderId", "OneToMany", "Owned", "Delete")
                    }
                },
                new CreateEntityProposal
                {
                    ModuleName = "OrderManagement",
                    Name = "OrderItem",
                    Description = "Order item",
                    IsChildTable = true,
                    Fields = { Field("OrderId", maxLength: 50), Field("ProductName") }
                }
            }
        };
        var blueprint = CreateBlueprint();

        var before = CodeMasterProjectChangeSetRules.Validate(blueprint, proposal);
        Assert.False(before.IsValid);
        Assert.Contains(before.Errors, error => error.Contains("field types do not match", StringComparison.Ordinal));

        ProjectChangeSetIssueRepairs.AlignForeignKeyFieldTypes(proposal, []);

        var after = CodeMasterProjectChangeSetRules.Validate(blueprint, proposal);
        Assert.True(after.IsValid, string.Join(Environment.NewLine, after.Errors));
    }

    private static AiProjectBlueprintDto CreateBlueprint()
        => new()
        {
            Project = new AiProjectSummaryDto { Id = 1, ProjectName = "TestProject" },
            Controls =
            {
                new AiControlCatalogDto
                {
                    ControlType = "input",
                    PageSections = { "add", "edit", "search", "list", "detail" }
                }
            }
        };
}
