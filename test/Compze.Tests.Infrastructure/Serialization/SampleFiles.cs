using System.Text.Json;
using System.Text.Json.Nodes;
using Compze.Tests.Infrastructure.FileSystem;

namespace Compze.Tests.Infrastructure.Serialization;

public sealed class SampleFiles : IDisposable
{
   readonly TemporaryDirectory _directory = new();

   public string Folder => _directory.Directory.FullName;

   public IReadOnlyList<string> GetSampleNames() => [..EnumerateFiles().Select(GetSampleName).Order(StringComparer.Ordinal)];

   public JsonObject Read(string sample) => JsonNode.Parse(File.ReadAllText(GetFile(sample).FullName))!.AsObject();

   public void Update(string sample, Action<JsonObject> change)
   {
      var content = Read(sample);
      change(content);
      File.WriteAllText(GetFile(sample).FullName, content.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
   }

   public static void RenameMember(JsonObject holder, string member, string renamed)
   {
      var value = holder[member]!.DeepClone();
      holder.Remove(member);
      holder[renamed] = value;
   }

   FileInfo GetFile(string sample) => EnumerateFiles().Single(it => GetSampleName(it) == sample);

   IEnumerable<FileInfo> EnumerateFiles() => _directory.Directory.EnumerateFiles("*.json", SearchOption.AllDirectories);

   static string GetSampleName(FileInfo file) => $"{file.Directory!.Name}/{Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(file.Name))}";

   public void Dispose() => _directory.Dispose();
}
