namespace Compze.Tests.Infrastructure.Matrix;

public static class DIContainerExtensions
{
   public static TValue ValueFor<TValue>(
      this DIContainer container,
      TValue autofac,
      TValue microsoft) where TValue : notnull =>
      container switch
      {
         DIContainer.Autofac   => autofac,
         DIContainer.Microsoft => microsoft,
         _                     => throw new ArgumentOutOfRangeException(nameof(container), container, $"Unsupported DI container: {container}")
      };
}
