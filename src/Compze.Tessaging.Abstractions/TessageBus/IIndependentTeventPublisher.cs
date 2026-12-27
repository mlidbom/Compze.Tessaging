
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus;

///<summary>Publishes tevents from code that runs outside any unit of work. Each publish runs in a unit of work of<br/>
/// its own. A singleton, so an application's classes can take it as a constructor dependency.</summary>
///<remarks>Publishing inside a transaction throws an <see cref="InvalidOperationException"/>. Use<br/>
/// <see cref="IUnitOfWorkTeventPublisher"/> there.</remarks>
public interface IIndependentTeventPublisher
{
   ///<summary>Publishes <paramref name="tevent"/> in a unit of work of its own, on the calling thread. See<br/>
   /// <see cref="IUnitOfWorkTeventPublisher.Publish"/>. When it returns, the unit of work has committed: the<br/>
   /// tevent's handlers in this endpoint have run, and an <see cref="IExactlyOnceTevent"/> is stored for delivery<br/>
   /// to other endpoints.</summary>
   void Publish(ITevent tevent);

   ///<summary>Publishes <paramref name="tevent"/> in a unit of work of its own. See<br/>
   /// <see cref="IUnitOfWorkTeventPublisher.PublishAsync"/>. When the task completes, the unit of work has<br/>
   /// committed: the tevent's handlers in this endpoint have run, and an <see cref="IExactlyOnceTevent"/> is<br/>
   /// stored for delivery to other endpoints.</summary>
   ///<param name="tevent">The tevent to publish.</param>
   ///<param name="cancellationToken">Cancels the publish. The unit of work then rolls back.</param>
   Task PublishAsync(ITevent tevent, CancellationToken cancellationToken = default);
}
