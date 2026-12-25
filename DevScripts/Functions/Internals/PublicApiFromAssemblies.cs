#:property UseAppHost=false
#:property PublishAot=false
// UseAppHost: dotnet starts this DLL through its installed host. A scenario's temporary folder can put a generated executable past Windows' path limit.
// PublishAot: not published, so it needs no NativeAOT, whose packs a file-based program restores by default: two runs restoring them at
// once, on an empty package cache, fail on each other's files.
// C-Compare-PublicApi supplements DocFX's declarations with extension block members and the parameterless constructors
// the compiler supplies. The caller has DocFX's declarations and knows which constructors it already listed.
// Arguments: <assembly path>...
// Each line gives the assembly, the declaring type's DocFX uid, the member's key, its kind and its declaration, tab-separated.
// Run with: dotnet run --file PublicApiFromAssemblies.cs -- <assembly paths>

using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

foreach(var assemblyPath in args)
{
   using var peReader = new PEReader(File.OpenRead(assemblyPath));
   var reader = peReader.GetMetadataReader();
   var assembly = reader.GetString(reader.GetAssemblyDefinition().Name);
   foreach(var member in ParameterlessConstructors.GetPublicAndProtectedConstructors(reader).Concat(ExtensionBlocks.MembersIn(reader)))
      Console.Out.WriteLine(string.Join('\t', assembly, member.ClassUid, member.Key, member.Kind, member.Declaration));
}

sealed class ApiMember
{
   public required string ClassUid { get; init; }
   public required string Key { get; init; }
   public required string Kind { get; init; }
   public required string Declaration { get; init; }
}

static class ParameterlessConstructors
{
   public static IEnumerable<ApiMember> GetPublicAndProtectedConstructors(MetadataReader reader)
   {
      foreach(var handle in reader.TypeDefinitions)
      {
         var type = reader.GetTypeDefinition(handle);
         foreach(var methodHandle in type.GetMethods())
         {
            var method = reader.GetMethodDefinition(methodHandle);
            if(!reader.StringComparer.Equals(method.Name, ".ctor") || method.GetParameters().Count != 0) continue;
            var access = method.Attributes & MethodAttributes.MemberAccessMask;
            if(access is not (MethodAttributes.Public or MethodAttributes.Family)) continue;
            var visibility = access == MethodAttributes.Public ? "public" : "protected";
            var name = reader.GetString(type.Name).Split('`')[0];
            yield return new ApiMember
            {
               ClassUid = DocfxUid(reader, type), Key = "#ctor", Kind = "Constructor",
               Declaration = $"{visibility} {name}() (implicit)"
            };
         }
      }
   }

   static string DocfxUid(MetadataReader reader, TypeDefinition type)
   {
      var declaring = type.GetDeclaringType();
      var prefix = declaring.IsNil ? reader.GetString(type.Namespace) : DocfxUid(reader, reader.GetTypeDefinition(declaring));
      var name = reader.GetString(type.Name);
      return prefix.Length == 0 ? name : $"{prefix}.{name}";
   }
}

static class ExtensionBlocks
{
   public static IEnumerable<ApiMember> MembersIn(MetadataReader reader)
   {
      var names = new TypeNames();
      foreach(var classHandle in reader.TypeDefinitions)
      {
         var staticClass = reader.GetTypeDefinition(classHandle);
         if(!staticClass.GetDeclaringType().IsNil || (staticClass.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public) continue;
         var classUid = $"{reader.GetString(staticClass.Namespace)}.{reader.GetString(staticClass.Name)}";
         foreach(var groupingHandle in staticClass.GetNestedTypes())
         {
            var grouping = reader.GetTypeDefinition(groupingHandle);
            if(!reader.GetString(grouping.Name).StartsWith("<G>$", StringComparison.Ordinal)) continue;
            var receivers = GetReceiversByMarker(reader, names, grouping);

            foreach(var methodHandle in grouping.GetMethods())
            {
               var method = reader.GetMethodDefinition(methodHandle);
               if((method.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public || (method.Attributes & MethodAttributes.SpecialName) != 0) continue;
               var receiver = receivers[MarkerOf(reader, method.GetCustomAttributes())];
               var context = new GenericNames(receiver.TypeParameters, GenericParameterNames(reader, method.GetGenericParameters()));
               var signature = method.DecodeSignature(names, context);
               var name = reader.GetString(method.Name);
               var typeParameters = context.MethodParameters.Length > 0 ? $"<{string.Join(", ", context.MethodParameters)}>" : "";
               var parameters = Parameters(reader, names, method, signature.ParameterTypes);
               var isStatic = (method.Attributes & MethodAttributes.Static) != 0;
               yield return new ApiMember
               {
                  ClassUid = classUid, Kind = "Method",
                  Key = $"{receiver.Type}|{(isStatic ? "static " : "")}{name}``{context.MethodParameters.Length}({string.Join(",", signature.ParameterTypes)})",
                  Declaration = $"{receiver.Declaration} {(isStatic ? "static " : "")}{signature.ReturnType} {name}{typeParameters}({parameters})"
               };
            }

            foreach(var propertyHandle in grouping.GetProperties())
            {
               var property = reader.GetPropertyDefinition(propertyHandle);
               var accessors = property.GetAccessors();
               var publicAccessors = new[] { (handle: accessors.Getter, text: "get;"), (handle: accessors.Setter, text: "set;") }
                                    .Where(it => !it.handle.IsNil && (reader.GetMethodDefinition(it.handle).Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public)
                                    .ToList();
               if(publicAccessors.Count == 0) continue;
               var receiver = receivers[MarkerOf(reader, property.GetCustomAttributes())];
               var signature = property.DecodeSignature(names, new GenericNames(receiver.TypeParameters, []));
               var name = reader.GetString(property.Name);
               var isStatic = (reader.GetMethodDefinition(publicAccessors[0].handle).Attributes & MethodAttributes.Static) != 0;
               yield return new ApiMember
               {
                  ClassUid = classUid, Kind = "Property",
                  Key = $"{receiver.Type}|{(isStatic ? "static " : "")}{name}",
                  Declaration = $"{receiver.Declaration} {(isStatic ? "static " : "")}{signature.ReturnType} {name} {{ {string.Join(" ", publicAccessors.Select(it => it.text))} }}"
               };
            }
         }
      }
   }

   static Dictionary<string, Receiver> GetReceiversByMarker(MetadataReader reader, TypeNames names, TypeDefinition grouping)
   {
      var receivers = new Dictionary<string, Receiver>(StringComparer.Ordinal);
      foreach(var markerHandle in grouping.GetNestedTypes())
      {
         var marker = reader.GetTypeDefinition(markerHandle);
         var markerName = reader.GetString(marker.Name);
         if(!markerName.StartsWith("<M>$", StringComparison.Ordinal)) continue;
         var markerContext = new GenericNames(GenericParameterNames(reader, marker.GetGenericParameters()), []);
         foreach(var methodHandle in marker.GetMethods())
         {
            var method = reader.GetMethodDefinition(methodHandle);
            if(reader.GetString(method.Name) != "<Extension>$") continue;
            var signature = method.DecodeSignature(names, markerContext);
            var type = signature.ParameterTypes.Single();
            var parameterName = method.GetParameters().Select(it => reader.GetParameter(it)).Where(it => it.SequenceNumber == 1).Select(it => reader.GetString(it.Name)).FirstOrDefault();
            var typeParameters = markerContext.TypeParameters.Length > 0 ? $"<{string.Join(", ", markerContext.TypeParameters)}>" : "";
            var receiverName = parameterName switch { null or "" => "", "this" => " @this", _ => " " + parameterName };
            receivers[markerName] = new Receiver(type, $"extension{typeParameters}({type}{receiverName})", markerContext.TypeParameters);
         }
      }
      return receivers;
   }

   static string MarkerOf(MetadataReader reader, CustomAttributeHandleCollection attributes)
   {
      foreach(var handle in attributes)
      {
         var attribute = reader.GetCustomAttribute(handle);
         if(AttributeTypeName(reader, attribute) != "ExtensionMarkerAttribute") continue;
         var value = reader.GetBlobReader(attribute.Value);
         value.ReadUInt16();
         return value.ReadSerializedString() ?? "";
      }
      throw new InvalidOperationException("An extension block's member has no ExtensionMarkerAttribute naming its marker type.");
   }

   static string AttributeTypeName(MetadataReader reader, CustomAttribute attribute) => attribute.Constructor.Kind switch
   {
      HandleKind.MemberReference when reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is { Kind: HandleKind.TypeReference } parent
         => reader.GetString(reader.GetTypeReference((TypeReferenceHandle)parent).Name),
      HandleKind.MethodDefinition => reader.GetString(reader.GetTypeDefinition(reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType()).Name),
      _ => ""
   };

   static ImmutableArray<string> GenericParameterNames(MetadataReader reader, GenericParameterHandleCollection parameters)
      => [..parameters.Select(it => reader.GetString(reader.GetGenericParameter(it).Name))];

   static string Parameters(MetadataReader reader, TypeNames names, MethodDefinition method, ImmutableArray<string> types)
   {
      var byPosition = method.GetParameters().Select(it => reader.GetParameter(it)).Where(it => it.SequenceNumber > 0).ToDictionary(it => it.SequenceNumber);
      var declarations = new List<string>();
      for(var index = 0; index < types.Length; index++)
      {
         var type = types[index];
         if(!byPosition.TryGetValue(index + 1, out var parameter))
         {
            declarations.Add(type);
            continue;
         }
         var attributeNames = parameter.GetCustomAttributes().Select(it => AttributeTypeName(reader, reader.GetCustomAttribute(it))).ToHashSet(StringComparer.Ordinal);
         if(type.StartsWith("ref ", StringComparison.Ordinal))
            type = (parameter.Attributes & ParameterAttributes.Out) != 0 ? "out " + type[4..]
                 : attributeNames.Contains("IsReadOnlyAttribute") || attributeNames.Contains("RequiresLocationAttribute") ? "in " + type[4..]
                 : type;
         if(attributeNames.Contains("ParamArrayAttribute") || attributeNames.Contains("ParamCollectionAttribute")) type = "params " + type;
         var declaration = $"{type} {reader.GetString(parameter.Name)}";
         if((parameter.Attributes & ParameterAttributes.HasDefault) != 0) declaration += " = " + DefaultValue(reader, parameter.GetDefaultValue());
         else if((parameter.Attributes & ParameterAttributes.Optional) != 0) declaration += " = default";
         declarations.Add(declaration);
      }
      return string.Join(", ", declarations);
   }

   static string DefaultValue(MetadataReader reader, ConstantHandle handle)
   {
      if(handle.IsNil) return "default";
      var constant = reader.GetConstant(handle);
      var value = reader.GetBlobReader(constant.Value);
      return constant.TypeCode switch
      {
         ConstantTypeCode.NullReference => "null",
         ConstantTypeCode.Boolean => value.ReadBoolean() ? "true" : "false",
         ConstantTypeCode.Char => $"'{value.ReadChar()}'",
         ConstantTypeCode.SByte => value.ReadSByte().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.Byte => value.ReadByte().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.Int16 => value.ReadInt16().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.UInt16 => value.ReadUInt16().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.Int32 => value.ReadInt32().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.UInt32 => value.ReadUInt32().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.Int64 => value.ReadInt64().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.UInt64 => value.ReadUInt64().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.Single => value.ReadSingle().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.Double => value.ReadDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
         ConstantTypeCode.String => $"\"{value.ReadUTF16(value.Length)}\"",
         _ => "default"
      };
   }
}

sealed class Receiver(string type, string declaration, ImmutableArray<string> typeParameters)
{
   public string Type { get; } = type;
   public string Declaration { get; } = declaration;
   public ImmutableArray<string> TypeParameters { get; } = typeParameters;
}

sealed class GenericNames(ImmutableArray<string> typeParameters, ImmutableArray<string> methodParameters)
{
   public ImmutableArray<string> TypeParameters { get; } = typeParameters;
   public ImmutableArray<string> MethodParameters { get; } = methodParameters;
}

sealed class TypeNames : ISignatureTypeProvider<string, GenericNames>
{
   public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
   {
      PrimitiveTypeCode.Boolean => "bool", PrimitiveTypeCode.Byte => "byte", PrimitiveTypeCode.SByte => "sbyte", PrimitiveTypeCode.Char => "char",
      PrimitiveTypeCode.Int16 => "short", PrimitiveTypeCode.UInt16 => "ushort", PrimitiveTypeCode.Int32 => "int", PrimitiveTypeCode.UInt32 => "uint",
      PrimitiveTypeCode.Int64 => "long", PrimitiveTypeCode.UInt64 => "ulong", PrimitiveTypeCode.Single => "float", PrimitiveTypeCode.Double => "double",
      PrimitiveTypeCode.String => "string", PrimitiveTypeCode.Object => "object", PrimitiveTypeCode.IntPtr => "nint", PrimitiveTypeCode.UIntPtr => "nuint",
      PrimitiveTypeCode.Void => "void", _ => typeCode.ToString()
   };

   public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
   {
      var type = reader.GetTypeDefinition(handle);
      var name = WithoutArity(reader.GetString(type.Name));
      var declaring = type.GetDeclaringType();
      return declaring.IsNil ? name : GetTypeFromDefinition(reader, declaring, rawTypeKind) + "." + name;
   }

   public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
   {
      var reference = reader.GetTypeReference(handle);
      var name = WithoutArity(reader.GetString(reference.Name));
      return reference.ResolutionScope.Kind == HandleKind.TypeReference
                ? GetTypeFromReference(reader, (TypeReferenceHandle)reference.ResolutionScope, rawTypeKind) + "." + name
                : name;
   }

   public string GetTypeFromSpecification(MetadataReader reader, GenericNames genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
      => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

   public string GetSZArrayType(string elementType) => elementType + "[]";
   public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[{new string(',', shape.Rank - 1)}]";
   public string GetByReferenceType(string elementType) => "ref " + elementType;
   public string GetPointerType(string elementType) => elementType + "*";
   public string GetPinnedType(string elementType) => elementType;
   public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
   public string GetGenericTypeParameter(GenericNames genericContext, int index) => genericContext.TypeParameters[index];
   public string GetGenericMethodParameter(GenericNames genericContext, int index) => genericContext.MethodParameters[index];

   public string GetFunctionPointerType(MethodSignature<string> signature)
      => $"delegate*<{string.Join(", ", signature.ParameterTypes.Append(signature.ReturnType))}>";

   public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => genericType switch
   {
      "Nullable" when typeArguments.Length == 1 => typeArguments[0] + "?",
      "ValueTuple" => $"({string.Join(", ", typeArguments)})",
      _ => $"{genericType}<{string.Join(", ", typeArguments)}>"
   };

   static string WithoutArity(string name) => name.IndexOf('`') is var tick and >= 0 ? name[..tick] : name;
}
