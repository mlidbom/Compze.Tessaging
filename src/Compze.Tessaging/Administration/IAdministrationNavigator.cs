namespace Compze.Tessaging.Administration;

///<summary>Navigates an endpoint's administration API. It accepts only the tueries and tommands of that API.</summary>
///<remarks>Begin with the tueries of <see cref="EndpointAdministration"/>. The resources contain further ones,<br/>
/// such as <see cref="FailedTessagesPage.Next"/> and <see cref="FailedTessageResource.Retry"/>. A call inside a<br/>
/// transaction throws.</remarks>
public interface IAdministrationNavigator
{
   ///<summary>Gets the result of <paramref name="tuery"/>.</summary>
   ///<param name="tuery">The tuery, such as <see cref="EndpointAdministration.FailedTessages"/>.</param>
   ///<param name="cancellationToken">Cancels the call.</param>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the<br/>
   /// result arrived.</exception>
   Task<TResult> GetAsync<TResult>(IAdministrationTuery<TResult> tuery, CancellationToken cancellationToken = default) where TResult : class;

   ///<summary>Posts <paramref name="tommand"/>. Completes when the endpoint has executed it.</summary>
   ///<param name="tommand">The tommand, such as <see cref="FailedTessageResource.Retry"/>.</param>
   ///<param name="cancellationToken">Cancels the call, unless the endpoint has already executed the tommand. If a<br/>
   /// retry is cancelled, the tessage is still marked failed.</param>
   ///<exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the<br/>
   /// endpoint had executed the tommand.</exception>
   ///<exception cref="InvalidOperationException">A tessage was retried before the endpoint had started or after<br/>
   /// its stop had ended, or its type no longer exists in the endpoint's code.</exception>
   Task PostAsync(IAdministrationTommand tommand, CancellationToken cancellationToken = default);
}
