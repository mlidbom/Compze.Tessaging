using Compze.Threading.Tasks;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia._private;

namespace Compze.Tessaging.Typermedia;

#pragma warning disable CA1068 // The caller's token precedes the optional deadline on every navigation entry point.
public static class NavigationSpecificationTessageMI
{
   public static NavigationSpecification Post(this IRemotableTypermediaTommand tommand) => NavigationSpecification.Post(tommand);

   public static NavigationSpecification<TResult> Post<TResult>(this IRemotableTypermediaTommand<TResult> typermediaTommand) where TResult : class => NavigationSpecification.Post(typermediaTommand);

   public static NavigationSpecification<TResult> Get<TResult>(this IRemotableTuery<TResult> tuery) where TResult : class => NavigationSpecification.Get(tuery);


   public static TResult PostOn<TResult>(this IRemotableTypermediaTommand<TResult> typermediaTommand, IRemotableTypermediaNavigator navigator, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) where TResult : class => NavigationSpecification.Post(typermediaTommand).NavigateOn(navigator, cancellationToken, deadline);

   public static TResult GetOn<TResult>(this IRemotableTuery<TResult> tuery, IRemotableTypermediaNavigator navigator, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) where TResult : class => NavigationSpecification.Get(tuery).NavigateOn(navigator, cancellationToken, deadline);

   extension(NavigationSpecification @this)
   {
      ///<summary>Runs the navigation synchronously, on the calling thread. One deadline applies to all its steps.</summary>
      public void NavigateOn(IRemotableTypermediaNavigator navigator, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) =>
         @this.Navigate(new OngoingNavigation(navigator, cancellationToken, deadline));
   }

   extension<TResult>(NavigationSpecification<TResult> @this)
   {
      ///<summary>Runs the navigation synchronously, on the calling thread, and returns its result. One deadline<br/>
      /// applies to all its steps.</summary>
      public TResult NavigateOn(IRemotableTypermediaNavigator navigator, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) =>
         @this.Navigate(new OngoingNavigation(navigator, cancellationToken, deadline));
   }

   extension(IRemotableTypermediaNavigator navigator)
   {
      public TResult Navigate<TResult>(NavigationSpecification<TResult> navigationSpecification, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) => navigationSpecification.NavigateOn(navigator, cancellationToken, deadline);
      public async Task<TResult> NavigateAsync<TResult>(NavigationSpecification<TResult> navigationSpecification, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) => await navigationSpecification.NavigateAsync(new OngoingNavigation(navigator, cancellationToken, deadline)).caf();
      public void Navigate(NavigationSpecification navigationSpecification, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) => navigationSpecification.NavigateOn(navigator, cancellationToken, deadline);
      public async Task NavigateAsync(NavigationSpecification navigationSpecification, CancellationToken cancellationToken = default, RemoteCallDeadline? deadline = null) => await navigationSpecification.NavigateAsync(new OngoingNavigation(navigator, cancellationToken, deadline)).caf();
   }
}
