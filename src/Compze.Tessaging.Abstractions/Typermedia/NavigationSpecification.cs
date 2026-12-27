using Compze.Threading.Tasks;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Typermedia._internal;

namespace Compze.Tessaging.Typermedia;

///<summary>Describes a navigation of a typermedia API that ends with posting a tommand without a result. The<br/>
/// navigation can have several steps, each built from the result of the one before. Its static methods begin a<br/>
/// navigation.</summary>
///<remarks>Nothing runs until it is navigated, with its <c>NavigateOn</c> method or a navigator's <c>Navigate</c><br/>
/// or <c>NavigateAsync</c>, in Compze.Tessaging. It can be navigated any number of times.</remarks>
public abstract class NavigationSpecification
{
   ///<summary>A navigation that posts <paramref name="tommand"/>.</summary>
   public static NavigationSpecification Post(IRemotableTypermediaTommand tommand) => new VoidTommand(tommand);

   ///<summary>A navigation that begins with getting the result of <paramref name="tuery"/>.</summary>
   public static NavigationSpecification<TResult> Get<TResult>(IRemotableTuery<TResult> tuery) where TResult : class => new StartTuery<TResult>(tuery);

   ///<summary>A navigation that begins with posting <paramref name="typermediaTommand"/>.</summary>
   public static NavigationSpecification<TResult> Post<TResult>(IRemotableTypermediaTommand<TResult> typermediaTommand) where TResult : class => new StartTommand<TResult>(typermediaTommand);

   internal abstract void Navigate(IOngoingNavigation navigation);

   internal abstract Task NavigateAsync(IOngoingNavigation navigation);

   class StartTuery<TResult> : NavigationSpecification<TResult> where TResult : class
   {
      readonly IRemotableTuery<TResult> _start;

      internal StartTuery(IRemotableTuery<TResult> start) => _start = start;

      internal override TResult Navigate(IOngoingNavigation navigation) => navigation.Get(_start);

      internal override async Task<TResult> NavigateAsync(IOngoingNavigation navigation) => await navigation.GetAsync(_start).caf();
   }

   class StartTommand<TResult> : NavigationSpecification<TResult> where TResult : class
   {
      readonly IRemotableTypermediaTommand<TResult> _start;

      internal StartTommand(IRemotableTypermediaTommand<TResult> start) => _start = start;

      internal override TResult Navigate(IOngoingNavigation navigation) => navigation.Post(_start);

      internal override async Task<TResult> NavigateAsync(IOngoingNavigation navigation) => await navigation.PostAsync(_start).caf();
   }

   class VoidTommand(IRemotableTypermediaTommand tommand) : NavigationSpecification
   {
      readonly IRemotableTypermediaTommand _tommand = tommand;

      internal override void Navigate(IOngoingNavigation navigation) => navigation.Post(_tommand);

      internal override async Task NavigateAsync(IOngoingNavigation navigation) => await navigation.PostAsync(_tommand).caf();
   }
}

///<summary>Describes a navigation of a typermedia API that ends with a <typeparamref name="TResult"/>. Its methods<br/>
/// add a step, built from the result of the one before. See <see cref="NavigationSpecification"/>.</summary>
public abstract class NavigationSpecification<TResult>
{
   internal abstract TResult Navigate(IOngoingNavigation navigation);

   internal abstract Task<TResult> NavigateAsync(IOngoingNavigation navigation);

   ///<summary>Adds a step that computes a value from the result of the step before, without a call.</summary>
   public NavigationSpecification<TNext> Select<TNext>(Func<TResult, TNext> select) => new NavigationSpecification<TNext>.SelectTuery<TResult>(this, select);

   ///<summary>Adds a last step that posts a tommand without a result.</summary>
   ///<param name="next">Returns the tommand, given the result of the step before.</param>
   public NavigationSpecification Post(Func<TResult, IRemotableTypermediaTommand> next) => new PostVoidTommand<TResult>(this, next);

   ///<summary>Adds a step that gets the result of a tuery.</summary>
   ///<param name="next">Returns the tuery, given the result of the step before.</param>
   public NavigationSpecification<TNext> Get<TNext>(Func<TResult, IRemotableTuery<TNext>> next) where TNext : class => new ContinuationTuery<TNext>(this, next);

   ///<summary>Adds a step that posts a tommand and gets its result.</summary>
   ///<param name="next">Returns the tommand, given the result of the step before.</param>
   public NavigationSpecification<TNext> Post<TNext>(Func<TResult, IRemotableTypermediaTommand<TNext>> next) where TNext : class => new PostTommand<TNext>(this, next);

   class SelectTuery<TPrevious> : NavigationSpecification<TResult>
   {
      readonly NavigationSpecification<TPrevious> _previous;
      readonly Func<TPrevious, TResult> _select;

      internal SelectTuery(NavigationSpecification<TPrevious> previous, Func<TPrevious, TResult> select)
      {
         _previous = previous;
         _select = select;
      }

      internal override TResult Navigate(IOngoingNavigation navigation)
      {
         var previousResult = _previous.Navigate(navigation);
         navigation.ThrowIfStepCannotStart();
         return _select(previousResult);
      }

      internal override async Task<TResult> NavigateAsync(IOngoingNavigation navigation)
      {
         var previousResult = await _previous.NavigateAsync(navigation).caf();
         navigation.ThrowIfStepCannotStart();
         return _select(previousResult);
      }
   }

   class ContinuationTuery<TNext> : NavigationSpecification<TNext> where TNext : class
   {
      readonly NavigationSpecification<TResult> _previous;
      readonly Func<TResult, IRemotableTuery<TNext>> _nextTuery;

      internal ContinuationTuery(NavigationSpecification<TResult> previous, Func<TResult, IRemotableTuery<TNext>> nextTuery)
      {
         _previous = previous;
         _nextTuery = nextTuery;
      }

      internal override TNext Navigate(IOngoingNavigation navigation)
      {
         var previousResult = _previous.Navigate(navigation);
         navigation.ThrowIfStepCannotStart();
         return navigation.Get(_nextTuery(previousResult));
      }

      internal override async Task<TNext> NavigateAsync(IOngoingNavigation navigation)
      {
         var previousResult = await _previous.NavigateAsync(navigation).caf();
         navigation.ThrowIfStepCannotStart();
         var currentTuery = _nextTuery(previousResult);
         return await navigation.GetAsync(currentTuery).caf();
      }
   }

   class PostTommand<TNext> : NavigationSpecification<TNext> where TNext : class
   {
      readonly NavigationSpecification<TResult> _previous;
      readonly Func<TResult, IRemotableTypermediaTommand<TNext>> _next;
      internal PostTommand(NavigationSpecification<TResult> previous, Func<TResult, IRemotableTypermediaTommand<TNext>> next)
      {
         _previous = previous;
         _next = next;
      }

      internal override TNext Navigate(IOngoingNavigation navigation)
      {
         var previousResult = _previous.Navigate(navigation);
         navigation.ThrowIfStepCannotStart();
         return navigation.Post(_next(previousResult));
      }

      internal override async Task<TNext> NavigateAsync(IOngoingNavigation navigation)
      {
         var previousResult = await _previous.NavigateAsync(navigation).caf();
         navigation.ThrowIfStepCannotStart();
         var currentTommand = _next(previousResult);
         return await navigation.PostAsync(currentTommand).caf();
      }
   }

   class PostVoidTommand<TPrevious> : NavigationSpecification
   {
      readonly NavigationSpecification<TPrevious> _previous;
      readonly Func<TPrevious, IRemotableTypermediaTommand> _next;
      internal PostVoidTommand(NavigationSpecification<TPrevious> previous, Func<TPrevious, IRemotableTypermediaTommand> next)
      {
         _previous = previous;
         _next = next;
      }

      internal override void Navigate(IOngoingNavigation navigation)
      {
         var previousResult = _previous.Navigate(navigation);
         navigation.ThrowIfStepCannotStart();
         navigation.Post(_next(previousResult));
      }

      internal override async Task NavigateAsync(IOngoingNavigation navigation)
      {
         var previousResult = await _previous.NavigateAsync(navigation).caf();
         navigation.ThrowIfStepCannotStart();
         var currentTommand = _next(previousResult);
         await navigation.PostAsync(currentTommand).caf();
      }
   }
}
