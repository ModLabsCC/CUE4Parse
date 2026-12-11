using CUE4Parse_Conversion.Formats.Materials;
using CUE4Parse_Conversion.Options;
using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Exports;

namespace CUE4Parse_Conversion.Exporters;

public sealed class MaterialExporter(UMaterialInterface material) : ExporterBase(material)
{
    private CMaterialParams2? _parameters;
    private ExportSessionCache? _parameterCache;
    internal override IEnumerable<UObject> GetDependencies(CancellationToken ct)
    {
        var parameters = ReadParameters();
        foreach (var texture in LoadTextures(parameters, ct, Session.Options.AdditionalPbrTextures))
            yield return texture;

        if (Session.ResolveMaterial(material).OpacityTexture is { } opacity)
            yield return opacity;
    }

    private IEnumerable<UTexture> LoadTextures(CMaterialParams2 parameters, CancellationToken ct, IReadOnlySet<string>? extras = null)
    {
        HashSet<string>? paths = null;
        if (extras != null)
        {
            // Filter before queuing PNG work, retaining the original dependency order and aliases.
            var pbr = Session.ResolveMaterial(material);
            var inputs = new[] { pbr.BaseColorTexture, pbr.NormalTexture, pbr.OrmTexture,
                pbr.OcclusionTexture, pbr.EmissiveTexture, pbr.OpacityTexture };
            paths = inputs.OfType<UTexture>().Select(t => t.GetPathName()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var extraRefs = extras == null ? null : parameters.Textures
            .Where(pair => extras.Contains(pair.Key)).Select(pair => pair.Value).ToHashSet();
        foreach (var ptr in parameters.Textures.Values.Distinct())
        {
            ct.ThrowIfCancellationRequested();
            if (!ptr.TryLoad<UTexture>(out var texture)) continue;
            if (paths == null || extraRefs!.Contains(ptr) || paths.Contains(texture.GetPathName()))
                yield return texture;
        }
    }

    private CMaterialParams2 ReadParameters()
    {
        if (!ReferenceEquals(_parameterCache, Session.Cache))
        {
            _parameters = null;
            _parameterCache = Session.Cache;
        }

        return _parameters ??= Session.Cache.ReadParameters(material, Session.Options.MaterialDepth);
    }

    protected override IReadOnlyList<ExportFile> BuildExportFiles(CancellationToken ct = default)
    {
        Log.Debug("Extracting material parameters (depth: {Depth})", Session.Options.MaterialDepth);

        var parameters = ReadParameters();

        var files = new List<ExportFile> { new JsonMaterialFormat().Build(ObjectName, parameters) };
        if (Session.Options.MeshFormat is EMeshFormat.USD)
        {
            files.Add(new UsdMaterialFormat(Session).Build(ObjectName, Session.ResolveMaterial(material), SaveDirectory));
        }

        if (!Session.AttachMaterials)
        {
            foreach (var texture in LoadTextures(parameters, ct))
            {
                Session.Add(texture);
            }
        }

        return files;
    }
}
