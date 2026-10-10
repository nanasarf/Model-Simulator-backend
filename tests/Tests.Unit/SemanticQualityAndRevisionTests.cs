using System.Text.Json;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Simulations.Core.Authoring;

namespace Tests.Unit;

public sealed class SemanticQualityAndRevisionTests
{
    private static ScenarioBlueprint Market(string mechanism = "DemandIncrease") =>
        new ScenarioPlanToBlueprintBuilder().Build(HostedAuthoringHardeningTests.Plan(mechanism), HostedAuthoringHardeningTests.Catalog());
    private static ScenarioBlueprint Macro() => new ScenarioPlanToBlueprintBuilder().Build(
        HostedAuthoringHardeningTests.Plan("NegativeSupplyShock", true), HostedAuthoringHardeningTests.Catalog(true));
    private static void Warning(ScenarioBlueprint b, string code, string? prompt = null) =>
        Assert.Contains(new ScenarioSemanticValidator().Validate(b, prompt).Warnings, w => w.Code == code);

    [Fact] public void Income_is_shift_not_movement_along_curve() => Warning(Market() with {
        Summary = "Income increases cause movement along the demand curve." }, "semantic.movement_vs_shift", "Income and demand");
    [Fact] public void Contrast_between_shift_and_movement_is_not_a_false_warning()
    {
        var r = new ScenarioSemanticValidator().Validate(Market() with { Summary = "Distinguish a demand shift from movement along the curve." }, "Income and demand");
        Assert.DoesNotContain(r.Warnings, w => w.Code == "semantic.movement_vs_shift");
    }
    [Fact] public void Normal_good_language_is_flagged_for_unrelated_context() => Warning(Market() with {
        Summary = "Assume a normal good." }, "semantic.irrelevant_good_classification", "Changes in tastes shift demand");
    [Fact] public void Normal_good_language_is_grounded_for_income_prompt()
    {
        var r = new ScenarioSemanticValidator().Validate(Market() with { Summary = "Assume a normal good." }, "Rising consumer income");
        Assert.DoesNotContain(r.Warnings, w => w.Code == "semantic.irrelevant_good_classification");
    }
    [Fact] public void Income_and_inferior_good_must_match_shock_direction() => Warning(Market() with {
        Summary = "Higher income reduces demand for an inferior good." }, "semantic.income_direction_mismatch", "Income and inferior goods");
    [Fact] public void Supply_cost_loss_is_not_automatically_deadweight_loss() => Warning(Market("SupplyDecrease") with {
        Summary = "Higher production costs create deadweight loss." }, "semantic.ungrounded_deadweight_loss");
    [Fact] public void Qualified_no_deadweight_loss_claim_is_not_flagged()
    {
        var r = new ScenarioSemanticValidator().Validate(Market("SupplyDecrease") with { Summary = "A supply shift does not by itself imply deadweight loss." });
        Assert.DoesNotContain(r.Warnings, w => w.Code == "semantic.ungrounded_deadweight_loss");
    }
    [Fact] public void Supply_shock_text_cannot_claim_demand_increased() => Warning(Market("SupplyDecrease") with {
        Summary = "Demand increases and shifts right." }, "semantic.shock_text_mismatch");
    [Fact] public void Supply_cost_direction_is_reviewed() => Warning(Market("SupplyDecrease") with {
        Summary = "Higher production costs shift supply right; price falls." }, "semantic.supply_cost_direction");
    [Fact] public void Stagflation_avoids_micro_good_classification() => Warning(Macro() with {
        InstructorNotes = "Assume a normal good." }, "semantic.irrelevant_good_classification");
    [Fact] public void Macro_cannot_claim_unmodeled_deadweight_loss() => Warning(Macro() with {
        Summary = "Measure deadweight loss from monetary tightening." }, "semantic.unmodeled_welfare_claim");
    [Fact] public void Unrelated_negation_cannot_hide_a_welfare_claim() => Warning(Market("SupplyDecrease") with {
        InstructorNotes = "Calculate deadweight loss from the supply shift. This is not executable code." }, "semantic.ungrounded_deadweight_loss");
    [Fact] public void Macro_cannot_promise_elimination_of_all_tradeoffs() => Warning(Macro() with {
        Summary = "Monetary policy can eliminate all tradeoffs." }, "semantic.policy_free_lunch");
    [Fact] public void Text_must_match_configured_shock_intensity() => Warning(Market() with {
        Summary = "A mild demand shock produces a visible shift." }, "semantic.shock_intensity_text_mismatch");
    [Fact] public void Stagflation_requires_negative_supply_and_policy_support()
    {
        var b = Macro() with { ShockPool = [], Decisions = [] };
        Warning(b, "semantic.stagflation_supply_missing");
        Warning(b, "semantic.stagflation_tradeoff_missing");
    }
    [Fact] public void Valid_negative_supply_design_has_tradeoff_framing()
    {
        var r = new ScenarioSemanticValidator().Validate(Macro());
        Assert.DoesNotContain(r.Warnings, w => w.Code.StartsWith("semantic.stagflation_"));
    }
    [Fact] public void Nonbinding_price_control_cannot_be_called_binding() => Warning(Market("PriceCeiling") with {
        Summary = "A binding price ceiling.", StartingWorld = JsonSerializer.SerializeToElement(new {
            demandIntercept = 80, supplyIntercept = 40, demandSlope = 1, supplySlope = 1, policy = "PriceCeiling", priceCeiling = 90 })
        }, "semantic.price_control_binding_mismatch");
    [Fact] public void Equivalent_rule_formatting_or_ids_is_not_material()
    {
        var b = Market();
        var proposed = b with { Rules = b.Rules.Select(r => r with { Id = Guid.NewGuid().ToString(), Description = "  " + r.Description.ToUpperInvariant() + " " }).ToArray() };
        Assert.False(ScenarioRevisionEffectiveness.IsMaterial(b, proposed, "rules", "Clarify guidance"));
    }
    [Fact] public void Concrete_rule_presentation_change_is_material()
    {
        var b = Market(); var proposed = b with { Rules = b.Rules.Select(r => r with {
            Description = "Before bidding, predict the direction of price and quantity. After round two compare observed outcomes with baseline; explain why the curve shifted." }).ToArray() };
        Assert.True(ScenarioRevisionEffectiveness.IsMaterial(b, proposed, "rules", "Make the demand increase easier to observe"));
    }
    [Fact] public void Behavior_request_cannot_be_satisfied_by_prose_only()
    {
        var b = Market(); var proposed = b with { Rules = b.Rules.Select(r => r with { Description = "A different explanation" }).ToArray() };
        Assert.False(ScenarioRevisionEffectiveness.IsMaterial(b, proposed, "rules", "Change the behavior to restrict bidding"));
    }
    [Fact] public void A_supported_condition_change_can_satisfy_behavior_request()
    {
        var b = Market(); var proposed = b with { Rules = b.Rules.Select(r => r with {
            Conditions = JsonSerializer.SerializeToElement(new {kind="comparison",fact="price",@operator="gt",value=10}) }).ToArray() };
        Assert.True(ScenarioRevisionEffectiveness.IsMaterial(b, proposed, "rules", "Restrict behavior"));
        Assert.True(HostedAuthoringHardeningTests.Pipeline().Validate(proposed).IsValid);
    }
    [Fact] public void Shock_wording_alone_is_not_material()
    {
        var b = Market(); var p = b with { ShockPool = b.ShockPool.Select(s => s with { Title = "More dramatic shock" }).ToArray() };
        Assert.False(ScenarioRevisionEffectiveness.IsMaterial(b,p,"shocks","Increase shock intensity"));
    }
    [Fact] public void Shock_revision_must_change_the_requested_round_not_just_intensity()
    {
        var b=Market();var p=b with {ShockPool=b.ShockPool.Select(s=>s with {Severity="Mild"}).ToArray()};
        Assert.False(ScenarioRevisionEffectiveness.IsMaterial(b,p,"shocks","Move the shock to round 3"));
        p=p with {ShockPool=p.ShockPool.Select(s=>s with {SuggestedRound=3}).ToArray()};
        Assert.True(ScenarioRevisionEffectiveness.IsMaterial(b,p,"shocks","Move the shock to round 3"));
    }
    [Fact] public void Shock_revision_must_match_the_requested_intensity()
    {
        var b=Market();var p=b with {ShockPool=b.ShockPool.Select(s=>s with {Severity="Moderate"}).ToArray()};
        Assert.False(ScenarioRevisionEffectiveness.IsMaterial(b,p,"shocks","Make the shock mild"));
        p=p with {ShockPool=p.ShockPool.Select(s=>s with {Severity="Mild"}).ToArray()};
        Assert.True(ScenarioRevisionEffectiveness.IsMaterial(b,p,"shocks","Make the shock mild"));
    }
    [Fact] public void Assessment_alignment_must_change_dimensions_or_guidance()
    {
        var b=Market(); Assert.False(ScenarioRevisionEffectiveness.IsMaterial(b,b,"assessment","Align assessment with prediction"));
        var p=b with {AssessmentRubric=b.AssessmentRubric! with {Dimensions=b.AssessmentRubric!.Dimensions.Select(d=>d with {
            Description="Ask students to predict and explain the separate effects on equilibrium price and traded quantity."}).ToArray()}};
        Assert.True(ScenarioRevisionEffectiveness.IsMaterial(b,p,"assessment","Align assessment with prediction"));
    }
    [Fact] public async Task Equivalent_revision_gets_exactly_one_retry_and_explicit_status()
    {
        var plan=HostedAuthoringHardeningTests.Plan(); var provider=new SequenceProvider(plan,plan,plan);
        var current=Market(); var result=await Service(provider).ReviseAsync(current,"Rules","Clarify observations",current.ModelIdentifier,current.ModelVersion,1,default);
        Assert.Equal(2,provider.Requests.Count); Assert.Equal(2,result.Attempts); Assert.Equal("RevisionNotMaterial",result.Status);
        Assert.True(JsonElement.DeepEquals(ScenarioSections.Read(current,"rules"), result.ProposedSection));
        Assert.Empty(result.DependentSectionsAffected); Assert.Contains(result.RevisionIssues!,i=>i.Code=="ai.revision_not_material");
        Assert.Contains("previous revision",provider.Requests[1].ProfessorInstruction);
        Assert.NotNull(provider.Requests[0].LearningObjectives); Assert.NotNull(provider.Requests[0].NeighboringSections);
        Assert.Equal(20,result.Metadata.PromptTokens);
    }
    [Fact] public async Task Material_retry_preserves_neighbors_and_reports_dependencies()
    {
        var plan=HostedAuthoringHardeningTests.Plan(); var provider=new SequenceProvider(plan,plan with {
            InstructorExplanation="Before round two, sketch separate demand curves, predict price and quantity, then compare baseline and shock observations with a partner." });
        var current=Market(); var result=await Service(provider).ReviseAsync(current,"Rules","Make the shock easier to observe",current.ModelIdentifier,current.ModelVersion,1,default);
        Assert.Equal("MaterialRevision",result.Status); Assert.Equal(2,provider.Requests.Count);
        foreach(var section in ScenarioSections.All.Where(s=>s!="rules"))
            Assert.True(JsonElement.DeepEquals(ScenarioSections.Read(current,section),ScenarioSections.Read(result.ProposedBlueprint,section)),section);
        Assert.Contains("assessment",result.DependentSectionsAffected);
    }
    [Fact] public async Task First_material_revision_needs_no_retry()
    {
        var plan=HostedAuthoringHardeningTests.Plan() with {InstructorExplanation="Sketch, predict, record and compare the price/quantity change in pairs using a baseline table."};
        var provider=new SequenceProvider(plan);var b=Market();var r=await Service(provider).ReviseAsync(b,"rules","Improve observation guidance",b.ModelIdentifier,b.ModelVersion,1,default);
        Assert.Equal("MaterialRevision",r.Status);Assert.Single(provider.Requests);
    }
    [Fact] public async Task Fictional_shock_change_cannot_masquerade_as_material_rules_revision()
    {
        var plan=HostedAuthoringHardeningTests.Plan() with {InstructorExplanation="A mild shock makes the outcome more visible; compare both curves and report the new prices."};
        var provider=new SequenceProvider(plan,plan);var b=Market();var r=await Service(provider).ReviseAsync(b,"rules","Make changes easier to observe",b.ModelIdentifier,b.ModelVersion,1,default);
        Assert.Equal("RevisionNotMaterial",r.Status);Assert.Equal(2,r.Attempts);
        Assert.Contains(r.RevisionIssues!,i=>i.Code=="semantic.shock_intensity_text_mismatch");
        Assert.True(JsonElement.DeepEquals(ScenarioSections.Read(b,"rules"),r.ProposedSection));
    }
    [Fact] public async Task Simplified_objectives_preserve_professor_ids()
    {
        var b=Market(); b=b with {LearningObjectives=[new("professor-id",b.LearningObjectives[0].Description)],
            Rules=b.Rules.Select(r=>r with {LearningObjectiveCodes=new[]{"professor-id"}}).ToArray(),
            ShockPool=b.ShockPool.Select(s=>s with {LearningObjectiveCodes=new[]{"professor-id"}}).ToArray()};
        var provider=new SequenceProvider(HostedAuthoringHardeningTests.Plan() with {TeachingObjectives=["Explain why buyers want more after the shock."]});
        var r=await Service(provider).ReviseAsync(b,"LearningObjectives","Simplify wording",b.ModelIdentifier,b.ModelVersion,1,default);
        Assert.Equal("professor-id",r.ProposedBlueprint.LearningObjectives[0].Code);Assert.Equal("MaterialRevision",r.Status);
    }
    private static HostedScenarioAuthoringService Service(SequenceProvider provider)=>new(new Registry(provider),new ModelRecommendationService(),new Catalogs(),
        new ScenarioPlanToBlueprintBuilder(),HostedAuthoringHardeningTests.Pipeline(),new ScenarioSemanticValidator());
    private sealed class Catalogs:IAuthoringCapabilityCatalog {public AuthoringCatalog GetCatalog(string m,string v)=>HostedAuthoringHardeningTests.Catalog();}
    private sealed class Registry(IAiScenarioProvider provider):IAiScenarioProviderRegistry {public IAiScenarioProvider GetConfiguredProvider()=>provider;}
    private sealed class SequenceProvider(params ScenarioPlan[] plans):IAiScenarioProvider
    {
        public List<AiScenarioSectionRequest> Requests {get;}=[];
        public string ProviderId=>"test";public bool IsConfigured=>true;
        public Task<AiScenarioGenerationResponse> GeneratePlanAsync(AiScenarioGenerationRequest r,CancellationToken ct)=>throw new NotSupportedException();
        public Task<AiScenarioGenerationResponse> ReviseScenarioSectionAsync(AiScenarioSectionRequest r,CancellationToken ct)
        {Requests.Add(r);return Task.FromResult(new AiScenarioGenerationResponse(plans[Math.Min(Requests.Count-1,plans.Length-1)],new("test","test",true,10,20,null,TimeSpan.FromMilliseconds(1))));}
        public Task<AiProviderCapabilities> GetCapabilitiesAsync(CancellationToken ct)=>Task.FromResult(new AiProviderCapabilities("test",true,true,true));
    }
}
