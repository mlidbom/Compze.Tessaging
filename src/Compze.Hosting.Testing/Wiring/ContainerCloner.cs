using Compze.DependencyInjection.Abstractions;

namespace Compze.Hosting.Testing.Wiring;

///<summary>Clones dependency injection containers.</summary>
public static class ContainerCloner
{
   ///<summary>Builds a new container with the same registrations as this one. Components that are registered to<br/>
   /// delegate to the parent container are shared with this one.</summary>
   public static IDependencyInjectionContainer CloneAndBuild(this IDependencyInjectionContainer @this) =>
      @this.CreateCloneContainerBuilder().Build();
}
