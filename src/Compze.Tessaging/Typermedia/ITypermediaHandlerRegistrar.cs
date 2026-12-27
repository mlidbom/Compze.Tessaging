using Compze.Tessaging.Engine;

namespace Compze.Tessaging.Typermedia;

///<summary>Registers handlers of tueries and typermedia tommands. Can be used only until the callback it is passed<br/>
/// to returns.</summary>
public interface ITypermediaHandlerRegistrar
{
   ///<summary>Registers handlers of tommands that run in a unit of work:<br/>
   /// <see cref="TessageTypes.IAtMostOnceTypermediaTommand"/>s and strictly local tommands.</summary>
   ITypermediaTommandHandlerRegistrar Tommands { get; }

   ///<summary>Registers handlers of <see cref="TessageTypes.INonTransactionalTypermediaTommand"/>s, which run<br/>
   /// outside any transaction.</summary>
   INonTransactionalTypermediaTommandHandlerRegistrar NonTransactionalTommands { get; }

   ///<summary>Registers handlers of tueries.</summary>
   ITueryHandlerRegistrar Tueries { get; }
}
