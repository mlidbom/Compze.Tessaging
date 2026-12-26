using Compze.Internals.Contracts;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Endpoints;

///<summary>The tessage types whose handlers <see cref="IEndpoint.AwaitReadinessAsync"/> waits for: remotable<br/>
/// tueries and tommands.</summary>
///<remarks>Prefer <see cref="FromAssemblyContaining{TTessage}"/> or <see cref="FromNamespaceOf{TTessage}"/> to<br/>
/// <see cref="From"/>: they include types that are added later. A tevent type cannot be included, since it can<br/>
/// have any number of handlers.</remarks>
public class ReadinessTypes
{
   ///<summary>The tessage types.</summary>
   public IReadOnlyList<Type> Types { get; }

   ReadinessTypes(IReadOnlyList<Type> types) => Types = types;

   ///<summary>All concrete remotable tuery and tommand types in the assembly that contains<br/>
   /// <typeparamref name="TTessage"/>.</summary>
   ///<exception cref="InvalidOperationException">The assembly contains no such types.</exception>
   public static ReadinessTypes FromAssemblyContaining<TTessage>()
   {
      var assembly = typeof(TTessage).Assembly;
      var types = assembly.GetTypes().Where(IsRemotableSingleHandlerTessageType).ToList();
      State.Assert(types.Count > 0, $"The assembly {assembly.GetName().Name} contains no remotable single-handler tessage types (tueries, typermedia tommands, exactly-once tommands) — awaiting readiness for nothing is a composition error.");
      return new([..types]);
   }

   ///<summary>All concrete remotable tuery and tommand types in a namespace and the namespaces below it, in the<br/>
   /// assembly that contains <typeparamref name="TTessage"/>.</summary>
   ///<param name="ancestorLevels">How many levels above the namespace of <typeparamref name="TTessage"/> to start.<br/>
   /// 0 starts at that namespace itself.</param>
   ///<exception cref="InvalidOperationException">The namespaces contain no such types, or<br/>
   /// <paramref name="ancestorLevels"/> is too large.</exception>
   public static ReadinessTypes FromNamespaceOf<TTessage>(int ancestorLevels = 0)
   {
      var tessageNamespace = typeof(TTessage).Namespace;
      State.NotNull(tessageNamespace);
      var namespaceLevels = tessageNamespace.Split('.');
      State.Assert(ancestorLevels < namespaceLevels.Length,
                   $"Walking up {ancestorLevels} levels from the namespace {tessageNamespace} walks above the namespace root.");
      var rootNamespace = string.Join('.', namespaceLevels[..^ancestorLevels]);

      var types = typeof(TTessage).Assembly.GetTypes()
                                  .Where(type => type.Namespace is {} typeNamespace && (typeNamespace == rootNamespace || typeNamespace.StartsWithOrdinal(rootNamespace + ".")))
                                  .Where(IsRemotableSingleHandlerTessageType)
                                  .ToList();
      State.Assert(types.Count > 0, $"The namespace subtree {rootNamespace} contains no remotable single-handler tessage types (tueries, typermedia tommands, exactly-once tommands) — awaiting readiness for nothing is a composition error.");
      return new([..types]);
   }

   ///<summary>The given types.</summary>
   ///<param name="tessageTypes">At least one type. Each must be a concrete remotable tuery or tommand type.</param>
   ///<exception cref="InvalidOperationException"><paramref name="tessageTypes"/> is empty, or contains a type of<br/>
   /// another kind.</exception>
   public static ReadinessTypes From(params Type[] tessageTypes)
   {
      State.Assert(tessageTypes.Length > 0, () => "Awaiting readiness for nothing is a composition error.");
      foreach(var tessageType in tessageTypes)
         State.Assert(IsRemotableSingleHandlerTessageType(tessageType),
                      $"{tessageType.GetFullNameCompilable()} is not a remotable single-handler tessage type. Readiness is awaited on concrete tueries, typermedia tommands, and exactly-once tommands — tevents are multi-subscriber, have no one handler to await, and their delivery is fully served by the peer topology's queue-while-down machinery.");
      return new([..tessageTypes]);
   }

   static bool IsRemotableSingleHandlerTessageType(Type type) =>
      type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
      && (type.Is<IExactlyOneReceiverTessage>() && type.Is<IRemotableTessage>());
}
