namespace Compze.Tessaging.Tests.CodePolicies.Infrastructure;

static class DependencyPaths
{
   public static IEnumerable<string> Find(string root, Func<string, bool> isTarget)
   {
      var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
      var pending = new Queue<(string Package, string Path)>();
      pending.Enqueue((root, root));
      while(pending.TryDequeue(out var current))
      foreach(var dependency in DirectDependencies.GetFor(current.Package).Order(StringComparer.Ordinal))
      {
         if(!visited.Add(dependency)) continue;
         var path = $"{current.Path} -> {dependency}";
         if(isTarget(dependency)) yield return path;
         else pending.Enqueue((dependency, path));
      }
   }
}
