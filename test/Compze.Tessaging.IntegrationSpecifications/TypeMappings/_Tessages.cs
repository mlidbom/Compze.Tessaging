using System.Collections;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Tests.Infrastructure.Given_a_backend_endpoint_with_a_tommand_tevent_and_tuery_handler;

// ReSharper disable UnusedTypeParameter The variance of the type parameter is what the specifications are about.
#pragma warning disable CA1040 // Marker interfaces used for type-routing — a tevent's interface hierarchy IS its routing

namespace Compze.Tessaging.IntegrationSpecifications.TypeMappings;

public interface IIntegrationBestEffortTevent : IRemotableTevent;

public class IntegrationBestEffortTevent : IPriceTevent.Quoted, IIntegrationBestEffortTevent
{
   public int SequenceNumber { get; set; }
}

public class IntegrationTuery : Remotable.NonTransactional.Tueries.Tuery<string>;

public interface IUnmappedTevent : IRemotableTevent;

public class TeventWithUnmappedSupertype : IUnmappedTevent;

public interface IContravariantTevent<in T> : IRemotableTevent;

public class ContravariantTevent : IContravariantTevent<IPriceTevent.Quoted>;

public interface IConstrainedTevent : IRemotableTevent;

public interface ISelfConstrainedTevent<out TSelf> : IConstrainedTevent where TSelf : ISelfConstrainedTevent<TSelf>;

public class SelfConstrainedTevent : ISelfConstrainedTevent<SelfConstrainedTevent>;

public interface IConstructibleTevent<out T> : IConstrainedTevent where T : new();

public class ConstructibleTevent : IConstructibleTevent<Invoice>;

public class ConstructibleTeventWithUnmappedBaseClass : IConstructibleTevent<Letter>;

public interface IPairTevent<out TFirst, out TSecond> : IConstrainedTevent where TSecond : TFirst;

public class PairTevent : IPairTevent<Document, PrintedInvoice>;

public class PairTeventWithUnmappedInterface : IPairTevent<Document, SignedInvoice>;

public interface ILetterBoxTevent<out TBox> : IConstrainedTevent where TBox : IBox<Letter>;

public class LetterBoxTevent : ILetterBoxTevent<IBox<Letter>>;

public interface IBoxTevent<out TBox> : IRemotableTevent;

public class BoxAndLetterBoxTevent : ILetterBoxTevent<IBox<Letter>>, IBoxTevent<IBox<Letter>>;

public class LetterGridTevent : IBoxTevent<Letter[,]>;

public interface IListTevent<out TList> : IConstrainedTevent where TList : IList;

public class InvoiceListTevent : IListTevent<Invoice[]>;

public class LetterListTevent : IListTevent<Letter[]>;

public class LetterListOfListsTevent : IListTevent<Letter[][]>;

public class LetterBoxListTevent : IListTevent<IBox<Letter>[]>;

public interface IMailCollectionTevent<out TCollection> : IRemotableTevent where TCollection : ICollection<UnmappedMail>;

public class MailCollectionTevent : IMailCollectionTevent<Letter[]>;

public interface ILetterCollectionTevent<out TCollection> : IRemotableTevent where TCollection : ICollection<Letter>;

public class LetterCollectionTevent : ILetterCollectionTevent<Letter[]>;

public interface IDocumentCollectionTevent<out TCollection> : IConstrainedTevent where TCollection : ICollection<Document>;

public class InvoiceCollectionTevent : IDocumentCollectionTevent<Invoice[]>;

public interface IConversionTevent<out T> : IConstrainedTevent where T : IConvertibleTo<T>;

public class ConversionTevent : IConversionTevent<Envelope>;

public class Document;

public interface IPayable;

public class Invoice : Document, IPayable;

public interface IPrinted;

public class PrintedInvoice : Invoice, IPrinted;

public interface IUnmappedSigned;

public class SignedInvoice : Invoice, IUnmappedSigned;

public class UnmappedMail;

public class Letter : UnmappedMail;

public interface IBox<out TContent>;

public interface IConvertibleTo<T>;

///<summary><see cref="IConversionTevent{T}"/> can have an <see cref="IConvertibleBox{TContent}"/> of <see cref="UnmappedMail"/> as its type argument,<br/>
/// but not one of <see cref="Letter"/>.</summary>
public interface IConvertibleBox<out TContent> : IConvertibleTo<IConvertibleBox<UnmappedMail>>;

public class Envelope : IConvertibleBox<Letter>, IConvertibleTo<Envelope>;

public interface IEntityTevent<out TEntity> : IConstrainedTevent where TEntity : IEntity<TEntity>;

public class EntityTevent : IEntityTevent<Customer>;

public interface IEntity<out TSelf> where TSelf : IEntity<TSelf>;

public interface IUnmappedNamed;

public class Customer : IEntity<Customer>, IUnmappedNamed;

public interface IComparableTevent<out T> : IConstrainedTevent where T : IComparable<T>;

public class ComparableTevent : IComparableTevent<IRevision>;

public interface IRevision : IComparable<IRevision>;
