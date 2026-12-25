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
      readonly GoneType? _goneType;

      internal static TessageType Create(TypeId storedType, TypeId? wrappedType) => new(storedType, wrappedType?.Type ?? DeclaredApplicationType(storedType.Type), goneType: null);
      internal static TessageType CreateGone(GoneType storedType) => new(storedType: null, applicationType: null, storedType);
      internal static TessageType CreateWithGoneWrappedType(TypeId storedType, GoneType wrappedType) => new(storedType, applicationType: null, wrappedType);

      TessageType(TypeId? storedType, Type? applicationType, GoneType? goneType)
      {
         _storedType = storedType;
         ApplicationType = applicationType;
         _goneType = goneType;
      }

      internal TypeId StoredType => _storedType._assert().NotNull();

      internal bool IsStoredTypeGone => _storedType == null;

      internal Type? ApplicationType { get; }

      internal bool IsGone => _goneType != null;

      internal GoneType GoneType => _goneType._assert().NotNull();

      internal string Name => _storedType?.Type.GetFullNameCompilable() ?? GoneType.Name;

      internal bool IsNonTransactionalTommand => typeof(IAtLeastOnceTommand).IsAssignableFrom(StoredType.Type) && !typeof(IExactlyOnceTommand).IsAssignableFrom(StoredType.Type);

      static Type DeclaredApplicationType(Type storedType) =>
         storedType.GetInterfaces().FirstOrDefault(it => it.IsGenericType && it.GetGenericTypeDefinition() == typeof(IPublisherTevent<>))?.GenericTypeArguments[0] ?? storedType;
   }
}
