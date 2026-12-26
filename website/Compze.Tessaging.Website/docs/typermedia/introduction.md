# Typermedia APIs

The most popular API in the world is a hypermedia API. You're using it right now: it's called the World Wide Web. Can
you imagine using it without links and forms, and getting only an int or a string instead? Why do we build APIs like that?

Compze extends hypermedia into Typermedia, which:

- **Routes [tueries](~/docs/concepts.md#tuery) and [tommands](~/docs/concepts.md#tommand) by their .NET types**, which gives you:
    - Routing without configuration
    - A simple, already well-known programming model
- **Can be fully explored**, much like a website, by:
    - Getting links: tueries
    - Posting forms: tommands
    - All with full type safety and autocomplete in your IDE
- **Encapsulates your domain better**, by exposing fewer implementation details than traditional APIs:
    - All domain logic, validation and available actions can be encapsulated in the .NET types that the API returns
    - The UI only needs to bind these types to UI components, without implementing any domain logic
    - You can test all application behavior without a UI framework
    - Changing the UI becomes far easier, and doesn't risk changing domain logic

> [!NOTE]
> Typermedia doesn't require distribution or asynchronous communication. An API whose tueries and tommands are strictly local can
> be executed synchronously, in the caller's process and on its thread. See [Typermedia in one process](in-one-process.md).

> [!NOTE]
> In-process, the performance overhead is negligible in most systems. Dispatching is essentially a dictionary lookup, with
> the tessage's type as the key.

## A first taste

In this accounts API, an account resource contains its data, and forms for changing its email and resetting its password:

[!code-csharp[](declaring-an-api.cs#resource)]

A client starts at the API's start resource, opens an account, and then changes its email. Each step uses a tommand from the
resource that the previous step returned:

[!code-csharp[](navigating.cs#navigation_specification)]

You can write all of this without leaving your IDE. Autocomplete lets you browse the API while you write code, not only at
runtime. This applies to all functionality of a domain that is exposed through a Typermedia API, not just to this simple
example.

Once you've used APIs like this, how would you feel about an API that gives you an `int` instead of a `GetAccountTuery`?

## The pages, in reading order

Typermedia is one of the two communication styles of [Tessaging](~/docs/tessaging/introduction.md). These pages build on
those about Tessaging: tueries and tommands are tessages, and [endpoints](~/docs/tessaging/endpoints.md) serve and
navigate remote APIs.

1. [Declaring a typermedia API](declaring-an-api.md): resources, their links and forms, the start resource, and the endpoint
   that serves them.
2. [Navigating a typermedia API](navigating.md): the navigator for remote APIs, navigation specifications, and what a
   navigation guarantees.
3. [An API that several endpoints serve](endpoint-addressed-tessages.md): tueries and tommands that are addressed to one of
   the endpoints.
4. [Typermedia in one process](in-one-process.md): strictly-local tueries and tommands, and the navigators that execute
   them.

Typermedia is part of the Compze.Tessaging package. Its tessage types and navigation specifications are in
Compze.Tessaging.Abstractions.
