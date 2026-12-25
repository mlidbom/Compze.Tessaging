using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Compze.Tests.Infrastructure.ConsumerProjects;

public sealed class ConsumerFile
{
   readonly string _relativePath;
   readonly string _code;

   public ConsumerFile(string relativePath, string code)
   {
      _relativePath = relativePath;
      _code = code;
   }

   internal Project AddTo(Project project)
   {
      var foldersAndName = _relativePath.Split('/');
      return project.AddDocument(foldersAndName[^1], SourceText.From(_code), foldersAndName[..^1], $"/{project.Name}/{_relativePath}").Project;
   }
}
