using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;
using Xunit;

namespace XIVHelper.Tests;

public class WindowLibraryTests
{
    private static string Repo()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "XIVHelper", "XIVHelper.csproj"))) folder = folder.Parent;
        Assert.True(folder is not null, $"no XIVHelper/XIVHelper.csproj above {AppContext.BaseDirectory}");
        return folder!.FullName;
    }

    // the window puts a private list of the library in order; a new version of the library may keep its pages elsewhere
    [Fact]
    public void The_version_of_the_library_the_plugin_ships_keeps_its_pages_where_the_window_reorders_them()
    {
        var project = XDocument.Load(Path.Combine(Repo(), "XIVHelper", "XIVHelper.csproj"));
        var version = project.Descendants("PackageReference").Single(item => (string?)item.Attribute("Include") == "RebornMaterial").Attribute("Version")!.Value;
        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
                       ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        var lib = Path.Combine(packages, "rebornmaterial", version, "lib");
        Assert.True(Directory.Exists(lib), $"RebornMaterial {version} is not in {packages}: restore or build the plugin project first");
        var dll = Assert.Single(Directory.GetFiles(lib, "RebornMaterial.dll", SearchOption.AllDirectories));
        using var file = new PEReader(File.OpenRead(dll));
        var meta = file.GetMetadataReader();
        var shell = Assert.Single(meta.TypeDefinitions.Select(meta.GetTypeDefinition),
            type => meta.GetString(type.Namespace) == "RebornMaterial" && meta.GetString(type.Name) == SettingsFile.ShellType);
        var pages = Assert.Single(shell.GetFields().Select(meta.GetFieldDefinition), field => meta.GetString(field.Name) == SettingsFile.ShellPages);
        Assert.Equal("System.Collections.Generic.List`1<RebornMaterial.M3Page>", pages.DecodeSignature(new Names(meta), null));
    }

    // type names of a signature, as far as a field of this library needs them
    private sealed class Names(MetadataReader meta) : ISignatureTypeProvider<string, object?>
    {
        private string Full(StringHandle space, StringHandle name) => meta.GetString(space) is { Length: > 0 } prefix ? $"{prefix}.{meta.GetString(name)}" : meta.GetString(name);

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            return Full(type.Namespace, type.Name);
        }

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            return Full(type.Namespace, type.Name);
        }

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => $"{genericType}<{string.Join(",", typeArguments)}>";

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[*]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType;

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
            => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
    }
}
