namespace Compze.Tessaging._private.Routing;

partial class CovariantPosition
{
   sealed class ArrayElement : CovariantPosition
   {
      internal ArrayElement(Type arrayType) : base(arrayType, index: 0, arrayType.GetElementType()!) {}

      internal override bool CanBeReplacedWith(Type supertype, out Type? result)
      {
         result = SurroundingType.IsSZArray ? supertype.MakeArrayType() : supertype.MakeArrayType(SurroundingType.GetArrayRank());
         return true;
      }
   }
}
