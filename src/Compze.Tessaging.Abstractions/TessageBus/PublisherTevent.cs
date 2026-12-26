using Compze.Internals.Contracts;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus;

///<summary>Wraps tevents that have no publisher-specific <see cref="IPublisherTevent{TTevent}"/> wrapper.</summary>
public static class PublisherTevent
{
   ///<summary>Wraps <paramref name="tevent"/> in a <see cref="PublisherTevent{TTevent}"/> of its runtime type. The<br/>
   /// wrapper is assignable to <see cref="IPublisherTevent{TTevent}"/> of every tevent type that<br/>
   /// <paramref name="tevent"/> is assignable to.</summary>
   public static IPublisherTevent<TTevent> WrapTevent<TTevent>(TTevent tevent) where TTevent : class, ITevent
   {
      Argument.NotNull(tevent);
      return (IPublisherTevent<TTevent>)Constructor.ForGenericType(typeof(PublisherTevent<>))
                                                   .WithArgument(tevent.GetType())
                                                   .Invoke(tevent);
   }

   internal static IPublisherTevent<ITevent> WrapIfNeeded(ITevent tevent)
   {
      //review: The tevent that wraps a tevent of a shared tomponent in Compze.Teventive, such as an IShippingAddressTevent<IAddressChanged>,
      //   is both a tevent of a taggregate and an IPublisherTevent. If it is published without the wrapper of its taggregate, it passes
      //   here as if it already identified its publisher, and is routed without it. Decide whether that can't happen, or needs an assertion.
      return tevent as IPublisherTevent<ITevent> ?? WrapTevent(tevent);
   }

   ///<summary><see cref="IPublisherTevent{TTevent}"/> of <paramref name="teventType"/>, or<br/>
   /// <paramref name="teventType"/> itself if it is a wrapper type. Every wrapped tevent of<br/>
   /// <paramref name="teventType"/> is assignable to it.</summary>
   public static Type GetWrapperInterfaceType(Type teventType) =>
      teventType.Is<IPublisherTevent<ITevent>>() ? teventType : typeof(IPublisherTevent<>).MakeGenericType(teventType);
}

///<summary>The wrapper of a tevent whose publisher does not wrap it itself. It does not identify the publisher.</summary>
public class PublisherTevent<TTevent>(TTevent tevent) : IPublisherTevent<TTevent>
   where TTevent : ITevent
{
   ///<inheritdoc/>
   public TTevent Tevent { get; } = tevent;
}
