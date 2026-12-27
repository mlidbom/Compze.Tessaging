namespace Compze.Tests.Infrastructure.Matrix;

#pragma warning disable CA1724 //A namespace elsewhere has the same name, which causes no problem here.
public enum Transport
{
   // ReSharper disable UnusedMember.Global values are referenced by name when the test-matrix configuration file is parsed
   NamedPipes = 2,
   Tcp = 3
   // ReSharper restore UnusedMember.Global
}
#pragma warning restore CA1724 //A namespace elsewhere has the same name, which causes no problem here.
