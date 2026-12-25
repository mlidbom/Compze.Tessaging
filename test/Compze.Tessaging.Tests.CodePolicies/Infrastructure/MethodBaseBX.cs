using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Compze.SystemBX;

namespace Compze.Tessaging.Tests.CodePolicies.Infrastructure;

static class MethodBaseBX
{
   extension(MethodBase @this)
   {
      public IEnumerable<MethodBase> GetCalledMethods()
      {
         var il = @this.GetMethodBody()?.GetILAsByteArray() ?? [];
         var position = 0;
         while(position < il.Length)
         {
            var opCode = IL.GetOpCode(il, position);
            position += opCode.Size;
            if(opCode.OperandType == OperandType.InlineMethod)
               yield return @this.Module.ResolveMethod(BitConverter.ToInt32(il, position), @this.GetDeclaringTypeArguments(), @this.GetMethodTypeArguments())!;
            position += IL.GetOperandSize(opCode, il, position);
         }
      }

      public string GetSourceMemberFullName()
      {
         var compilerGeneratedNames = new List<string>();
         if(IsCompilerGenerated(@this.Name)) compilerGeneratedNames.Add(@this.Name);

         var sourceType = @this.DeclaringType!;
         while(IsCompilerGenerated(sourceType.Name) && sourceType.DeclaringType is {} declaringType)
         {
            compilerGeneratedNames.Add(sourceType.Name);
            sourceType = declaringType;
         }

         var sourceMember = compilerGeneratedNames.Select(GetSourceMemberName).FirstOrDefault(name => name.Length > 0) ?? @this.Name;
         return $"{sourceType.FullName}.{sourceMember}";
      }

      public string ReadableSignature() =>
         $"{GetReadableTypeName(@this.DeclaringType!)}.{@this.Name}({string.Join(", ", @this.GetParameters().Select(parameter => GetReadableTypeName(parameter.ParameterType)))})";

      Type[]? GetDeclaringTypeArguments() => @this.DeclaringType is { IsGenericType: true } declaringType ? declaringType.GetGenericArguments() : null;

      Type[]? GetMethodTypeArguments() => @this.IsGenericMethod ? @this.GetGenericArguments() : null;
   }

   static bool IsCompilerGenerated(string name) => name.StartsWithOrdinal("<");

   static string GetReadableTypeName(Type type) =>
      type.IsGenericType ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(GetReadableTypeName))}>" : type.Name;

   static string GetSourceMemberName(string compilerGeneratedName) => compilerGeneratedName.TrimStart('<').Split('>')[0];

   static class IL
   {
      const byte TwoByteOpCodePrefix = 0xFE;

      static readonly IReadOnlyDictionary<ushort, OpCode> OpCodesByValue =
         typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
                        .Select(field => (OpCode)field.GetValue(null)!)
                        .ToDictionary(opCode => unchecked((ushort)opCode.Value));

      public static OpCode GetOpCode(byte[] il, int position) =>
         il[position] == TwoByteOpCodePrefix
            ? OpCodesByValue[(ushort)((TwoByteOpCodePrefix << 8) | il[position + 1])]
            : OpCodesByValue[il[position]];

      public static int GetOperandSize(OpCode opCode, byte[] il, int operandPosition) => opCode.OperandType switch
      {
         OperandType.InlineNone => 0,
         OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
         OperandType.InlineVar => 2,
         OperandType.InlineBrTarget or OperandType.InlineField or OperandType.InlineI or OperandType.InlineMethod or OperandType.InlineSig
            or OperandType.InlineString or OperandType.InlineTok or OperandType.InlineType or OperandType.ShortInlineR => 4,
         OperandType.InlineI8 or OperandType.InlineR => 8,
         OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, operandPosition), // the number of branch targets, then each target
         _ => throw new ArgumentOutOfRangeException(nameof(opCode), opCode.OperandType, $"{opCode.Name} has an operand type ECMA-335 doesn't define for a method body.")
      };
   }
}
