namespace Tests.Architecture;

public sealed class DependencyTests
{
    [Fact]
    public void World_contracts_and_model_runtime_are_separate_and_renderer_independent()
    {
        var assembly = typeof(SimulationPlatform.Simulations.Core.World.IWorldProjector).Assembly;
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), x =>
            x.Name!.Contains("Economics") || x.Name.Contains("Phaser") || x.Name.Contains("EntityFramework"));
        var model = typeof(SimulationPlatform.Simulations.Core.Contracts.ISimulationModel);
        Assert.DoesNotContain(model.GetMethods(), method =>
            method.ReturnType.Namespace?.Contains(".World") == true ||
            method.GetParameters().Any(p => p.ParameterType.Namespace?.Contains(".World") == true));
    }
    [Fact]
    public void Domain_has_no_reference_to_economics()
    {
        var references = typeof(SimulationPlatform.Domain.Runtime.SimulationSession).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(references, x => x.Name == "SimulationPlatform.Simulations.Economics");
    }

    [Theory]
    [InlineData(typeof(SimulationPlatform.Domain.Runtime.SimulationSession))]
    [InlineData(typeof(SimulationPlatform.Application.Actions.SubmitActionHandler))]
    [InlineData(typeof(SimulationPlatform.Identity.ApplicationUser))]
    [InlineData(typeof(SimulationPlatform.Infrastructure.Persistence.PlatformDbContext))]
    public void Core_layers_have_no_economics_reference(Type marker)
    {
        Assert.DoesNotContain(marker.Assembly.GetReferencedAssemblies(),
            reference => reference.Name == "SimulationPlatform.Simulations.Economics");
    }
}
