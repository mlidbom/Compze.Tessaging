using Compze.Internals.Contracts;

namespace Compze.Tessaging.Endpoints.Discovery;

///<summary>The address that an endpoint listens at. Two addresses are equal if their URIs are equal.</summary>
public class EndpointAddress : IEquatable<EndpointAddress>
{
   ///<summary>The address as a URI.</summary>
   public Uri Uri { get; }
   ///<summary>Creates an address from <paramref name="uri"/>.</summary>
   public EndpointAddress(Uri uri)
   {
      Argument.NotNullEmptyOrWhitespace(uri.AbsoluteUri);
      Uri = uri;
   }

   //Value semantics: the routers' reconciliation compares desired and connected addresses by value (hash sets and Contains).
   public bool Equals(EndpointAddress? other) => other is not null && other.GetType() == GetType() && other.Uri == Uri;
   public override bool Equals(object? obj) => Equals(obj as EndpointAddress);
   public override int GetHashCode() => Uri.GetHashCode();
   public override string ToString() => Uri.ToString();

   public static bool operator ==(EndpointAddress? left, EndpointAddress? right) => Equals(left, right);
   public static bool operator !=(EndpointAddress? left, EndpointAddress? right) => !Equals(left, right);
}
