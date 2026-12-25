using Compze.Tessaging.Typermedia;

namespace Compze.Tests.AbstractionsOnlyTapi;

public static class GreeterApi
{
   public static NavigationSpecification<string> GreetingTextFor(string name) =>
      NavigationSpecification.Get(new GreeterStartTuery())
                             .Get(start => start.GreetingOf(name))
                             .Select(greeting => greeting.Text);
}
