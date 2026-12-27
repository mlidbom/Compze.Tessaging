using Compze.Internals.Contracts;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;
using Compze.TypeIdentifiers;

namespace Compze.Tessaging._internal.SqlLayer.StoredTessageTypes;

partial class InboxTessageTypes
{
   internal sealed class TessageType
   {
      readonly TypeId? _storedType;
      readonly RemovedType? _removedType;

      internal static TessageType Create(TypeId storedType, TypeId? wrappedType) => new(storedType, wrappedType?.Type ?? DeclaredApplicationType(storedType.Type), removedType: null);
      internal static TessageType CreateRemoved(RemovedType storedType) => new(storedType: null, applicationType: null, storedType);
      internal static TessageType CreateWithRemovedWrappedType(TypeId storedType, RemovedType wrappedType) => new(storedType, applicationType: null, wrappedType);

      TessageType(TypeId? storedType, Type? applicationType, RemovedType? removedType)
      {
         _storedType = storedType;
         ApplicationType = applicationType;
         _removedType = removedType;
      }

      internal TypeId StoredType => _storedType._assert().NotNull();

      internal bool IsStoredTypeRemoved => _storedType == null;

      internal Type? ApplicationType { get; }

      internal bool IsRemoved => _removedType != null;

      internal RemovedType RemovedType => _removedType._assert().NotNull();

      internal string Name => _storedType?.Type.GetFullNameCompilable() ?? RemovedType.Name;

      internal bool IsNonTransactionalTommand => typeof(IAtLeastOnceTommand).IsAssignableFrom(StoredType.Type) && !typeof(IExactlyOnceTommand).IsAssignableFrom(StoredType.Type);

      static Type DeclaredApplicationType(Type storedType) =>
         storedType.GetInterfaces().FirstOrDefault(it => it.IsGenericType && it.GetGenericTypeDefinition() == typeof(IPublisherTevent<>))?.GenericTypeArguments[0] ?? storedType;
   }
}
