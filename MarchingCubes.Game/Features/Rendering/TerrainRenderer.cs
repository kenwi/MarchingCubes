using System.Numerics;
using System.Reflection;
using System.Text;
using MarchingCubes.Features.Camera;
using MarchingCubes.Features.Meshing;
using MarchingCubes.Features.Octree;
using Raylib_cs;

namespace MarchingCubes.Features.Rendering;

public sealed class TerrainRenderer : IDisposable
{
    static readonly Vector3 SunColor = new(0.85f, 0.80f, 0.72f);
    static readonly Vector3 AmbientColor = new(0.32f, 0.34f, 0.40f);
    static readonly Vector3 HeadlampColor = new(1.25f, 1.12f, 0.9f);
    const float HeadlampRange = 48f;

    Shader _lit;
    Shader _wire;
    Shader _sky;
    Shader _decal;
    Shader _color;
    Material _litMaterial;
    Material _wireMaterial;
    Material _decalMaterial;
    Material _colorMaterial;
    Texture2D _rock;
    Texture2D _dirt;
    Texture2D _finds;
    Texture2D _grass;
    int _rockLoc = -1;
    int _dirtLoc = -1;
    int _findsLoc = -1;
    int _spareLoc = -1;
    int _grassLoc = -1;
    readonly List<GpuMesh> _oreMeshes = new();
    object? _uploadedOre;
    int _uploadedOreCount;
    int _sunDirLoc = -1;
    int _sunColorLoc = -1;
    int _ambientLoc = -1;
    int _headlampPosLoc = -1;
    int _headlampForwardLoc = -1;
    int _headlampColorLoc = -1;
    int _headlampRangeLoc = -1;
    int _headlampEnabledLoc = -1;
    int _resolutionLoc = -1;
    int _camPosLoc = -1;
    int _camForwardLoc = -1;
    int _camRightLoc = -1;
    int _camUpLoc = -1;
    int _tanHalfFovLoc = -1;
    int _skySunLoc = -1;
    int _planetRadiusLoc = -1;
    int _seaLevelLoc = -1;
    int _boundingRadiusLoc = -1;
    int _glowLoc = -1;
    int _paletteLoc = -1;
    int _brushCenterLoc = -1;
    int _brushRadiusLoc = -1;
    int _brushStrengthLoc = -1;
    int _brushFalloffLoc = -1;
    int _brushShapeLoc = -1;
    int _brushBlendLoc = -1;
    int _brushRemoveLoc = -1;
    bool _ready;

    public SunLight Sun { get; } = new();

    public void Load(bool browser)
    {
        if (_ready)
            return;

        if (browser)
        {
            _lit = LoadWeb("terrain_web_vert.glsl", "terrain_web_frag.glsl");
            _wire = LoadWeb("wire_web_vert.glsl", "wire_web_frag.glsl");
            _sky = LoadWeb("screen_web_vert.glsl", "atmosphere_web_frag.glsl");
            _decal = LoadWeb("decal_web_vert.glsl", "decal_web_frag.glsl");
            _color = LoadWeb("color_web_vert.glsl", "color_web_frag.glsl");
        }
        else
        {
            _lit = LoadDesktop("terrain_desktop_vert.glsl", "terrain_desktop_frag.glsl");
            _wire = LoadDesktop("wire_desktop_vert.glsl", "wire_desktop_frag.glsl");
            _sky = LoadDesktop("screen_desktop_vert.glsl", "atmosphere_desktop_frag.glsl");
            _decal = LoadDesktop("decal_desktop_vert.glsl", "decal_desktop_frag.glsl");
            _color = LoadDesktop("color_desktop_vert.glsl", "color_desktop_frag.glsl");
        }

        BindMeshShader(_lit, lit: true);
        BindMeshShader(_wire, lit: false);
        BindMeshShader(_decal, lit: false);
        BindColorShader(_color);
        BindScreenShader(_sky);
        BindSkyUniforms();
        _sunDirLoc = Raylib.GetShaderLocation(_lit, "sunDirection");
        _sunColorLoc = Raylib.GetShaderLocation(_lit, "sunColor");
        _ambientLoc = Raylib.GetShaderLocation(_lit, "ambientColor");
        _headlampPosLoc = Raylib.GetShaderLocation(_lit, "cameraPosition");
        _headlampForwardLoc = Raylib.GetShaderLocation(_lit, "cameraForward");
        _headlampColorLoc = Raylib.GetShaderLocation(_lit, "headlampColor");
        _headlampRangeLoc = Raylib.GetShaderLocation(_lit, "headlampRange");
        _headlampEnabledLoc = Raylib.GetShaderLocation(_lit, "headlampEnabled");

        _rock = LoadPng("rock.png");
        _dirt = LoadPng("dirt.png");
        // One atlas for all dig finds keeps WebGL1 under the sampler budget.
        _finds = LoadPng("finds.png");
        _grass = LoadPng("grass.png");
        _rockLoc = Raylib.GetShaderLocation(_lit, "texture0");
        _dirtLoc = Raylib.GetShaderLocation(_lit, "texture1");
        _findsLoc = Raylib.GetShaderLocation(_lit, "texture2");
        _spareLoc = Raylib.GetShaderLocation(_lit, "texture3");
        _grassLoc = Raylib.GetShaderLocation(_lit, "texture4");
        unsafe
        {
            _lit.Locs[(int)ShaderLocationIndex.MapAlbedo] = _rockLoc;
            _lit.Locs[(int)ShaderLocationIndex.MapMetalness] = _dirtLoc;
            _lit.Locs[(int)ShaderLocationIndex.MapNormal] = _findsLoc;
            _lit.Locs[(int)ShaderLocationIndex.MapRoughness] = _spareLoc;
            _lit.Locs[(int)ShaderLocationIndex.MapOcclusion] = _grassLoc;
        }
        _litMaterial = Raylib.LoadMaterialDefault();
        _wireMaterial = Raylib.LoadMaterialDefault();
        _decalMaterial = Raylib.LoadMaterialDefault();
        _colorMaterial = Raylib.LoadMaterialDefault();
        _litMaterial.Shader = _lit;
        Raylib.SetMaterialTexture(ref _litMaterial, MaterialMapIndex.Albedo, _rock);
        Raylib.SetMaterialTexture(ref _litMaterial, MaterialMapIndex.Metalness, _dirt);
        Raylib.SetMaterialTexture(ref _litMaterial, MaterialMapIndex.Normal, _finds);
        // Bind the same atlas into the spare slot so the declared sampler stays valid.
        Raylib.SetMaterialTexture(ref _litMaterial, MaterialMapIndex.Roughness, _finds);
        Raylib.SetMaterialTexture(ref _litMaterial, MaterialMapIndex.Occlusion, _grass);
        _wireMaterial.Shader = _wire;
        _decalMaterial.Shader = _decal;
        _colorMaterial.Shader = _color;
        _brushCenterLoc = Raylib.GetShaderLocation(_decal, "brushCenter");
        _brushRadiusLoc = Raylib.GetShaderLocation(_decal, "brushRadius");
        _brushStrengthLoc = Raylib.GetShaderLocation(_decal, "brushStrength");
        _brushFalloffLoc = Raylib.GetShaderLocation(_decal, "brushFalloff");
        _brushShapeLoc = Raylib.GetShaderLocation(_decal, "brushShape");
        _brushBlendLoc = Raylib.GetShaderLocation(_decal, "brushBlend");
        _brushRemoveLoc = Raylib.GetShaderLocation(_decal, "brushRemove");
        ApplySun();
        _ready = true;
    }

    public void DrawSky(int width, int height, CameraFeature camera, MeshDebugView view)
    {
        if (!_ready || view == MeshDebugView.Wireframe || width <= 0 || height <= 0)
            return;

        camera.GetBasis(out Vector3 position, out Vector3 forward, out Vector3 right, out Vector3 up);
        Vector3 planetCamera = SunLight.ToPlanetCamera(position);
        Vector3 sun = Sun.Direction;
        float tanHalf = MathF.Tan(camera.FovDegrees * (MathF.PI / 360f));
        var resolution = new Vector2(width, height);
        float planet = SunLight.PlanetRadiusKm;
        float bound = planet + SunLight.AtmosphereThicknessKm;
        float sea = 0f;
        float glow = 1f;
        int palette = 0;

        Raylib.SetShaderValue(_sky, _resolutionLoc, resolution, ShaderUniformDataType.Vec2);
        Raylib.SetShaderValue(_sky, _camPosLoc, planetCamera, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_sky, _camForwardLoc, forward, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_sky, _camRightLoc, right, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_sky, _camUpLoc, up, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_sky, _tanHalfFovLoc, tanHalf, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sky, _skySunLoc, sun, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_sky, _planetRadiusLoc, planet, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sky, _seaLevelLoc, sea, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sky, _boundingRadiusLoc, bound, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sky, _glowLoc, glow, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_sky, _paletteLoc, palette, ShaderUniformDataType.Int);

        Rlgl.DisableDepthTest();
        Rlgl.DisableDepthMask();
        Raylib.BeginShaderMode(_sky);
        Raylib.DrawRectangle(0, 0, width, height, Color.White);
        Raylib.EndShaderMode();
        Rlgl.EnableDepthMask();
        Rlgl.EnableDepthTest();
    }

    public void Draw(OctreeFeature octree, CameraFeature camera)
    {
        if (!_ready)
            return;

        PrepareLit(camera);
        MeshDebugView view = octree.Params.DebugView;
        if (view != MeshDebugView.Wireframe)
            octree.Draw(_litMaterial);

        if (view != MeshDebugView.Solid)
        {
            Rlgl.EnableWireMode();
            octree.Draw(_wireMaterial);
            Rlgl.DisableWireMode();
        }
    }

    public void DrawBrush(
        OctreeFeature octree,
        Vector3 center,
        float radius,
        float strength,
        float falloff,
        float shape,
        float blend,
        bool remove)
    {
        if (!_ready || radius <= 0f)
            return;

        float removeValue = remove ? 1f : 0f;
        Raylib.SetShaderValue(_decal, _brushCenterLoc, center, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_decal, _brushRadiusLoc, radius, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_decal, _brushStrengthLoc, strength, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_decal, _brushFalloffLoc, falloff, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_decal, _brushShapeLoc, shape, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_decal, _brushBlendLoc, blend, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_decal, _brushRemoveLoc, removeValue, ShaderUniformDataType.Float);

        Rlgl.EnableColorBlend();
        Rlgl.SetBlendMode(BlendMode.Alpha);
        Rlgl.DisableDepthMask();
        octree.DrawOverlapping(_decalMaterial, center, radius + blend);
        Rlgl.EnableDepthMask();
    }

    public Material UnlitMaterial => _colorMaterial;
    public Material LitMaterial => _litMaterial;

    public void PrepareLit(CameraFeature camera)
    {
        if (!_ready)
            return;

        ApplySun();
        ApplyHeadlamp(camera);
        if (_rockLoc >= 0)
            Raylib.SetShaderValueTexture(_lit, _rockLoc, _rock);
        if (_dirtLoc >= 0)
            Raylib.SetShaderValueTexture(_lit, _dirtLoc, _dirt);
        if (_findsLoc >= 0)
            Raylib.SetShaderValueTexture(_lit, _findsLoc, _finds);
        if (_spareLoc >= 0)
            Raylib.SetShaderValueTexture(_lit, _spareLoc, _finds);
        if (_grassLoc >= 0)
            Raylib.SetShaderValueTexture(_lit, _grassLoc, _grass);
    }

    public void DrawOre(object source, IReadOnlyList<MeshData> meshes)
    {
        if (!_ready)
            return;

        if (_uploadedOre != source || _uploadedOreCount != meshes.Count)
        {
            foreach (GpuMesh mesh in _oreMeshes)
                mesh.Dispose();
            _oreMeshes.Clear();
            for (int i = 0; i < meshes.Count; i++)
            {
                var mesh = new GpuMesh();
                mesh.Upload(meshes[i]);
                _oreMeshes.Add(mesh);
            }

            _uploadedOre = source;
            _uploadedOreCount = meshes.Count;
        }

        for (int i = 0; i < _oreMeshes.Count; i++)
            _oreMeshes[i].Draw(_colorMaterial);
    }

    public void Dispose()
    {
        if (!_ready)
            return;
        Raylib.UnloadShader(_lit);
        Raylib.UnloadShader(_wire);
        Raylib.UnloadShader(_sky);
        Raylib.UnloadShader(_decal);
        Raylib.UnloadShader(_color);
        Raylib.UnloadTexture(_rock);
        Raylib.UnloadTexture(_dirt);
        Raylib.UnloadTexture(_finds);
        Raylib.UnloadTexture(_grass);
        foreach (GpuMesh mesh in _oreMeshes)
            mesh.Dispose();
        _oreMeshes.Clear();
        _ready = false;
    }

    void ApplySun()
    {
        Raylib.SetShaderValue(_lit, _sunDirLoc, Sun.Direction, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_lit, _sunColorLoc, SunColor, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_lit, _ambientLoc, AmbientColor, ShaderUniformDataType.Vec3);
    }

    void ApplyHeadlamp(CameraFeature camera)
    {
        camera.GetBasis(out Vector3 position, out Vector3 forward, out _, out _);
        float enabled = camera.HeadlampEnabled ? 1f : 0f;
        float range = HeadlampRange;
        Raylib.SetShaderValue(_lit, _headlampPosLoc, position, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_lit, _headlampForwardLoc, forward, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_lit, _headlampColorLoc, HeadlampColor, ShaderUniformDataType.Vec3);
        Raylib.SetShaderValue(_lit, _headlampRangeLoc, range, ShaderUniformDataType.Float);
        Raylib.SetShaderValue(_lit, _headlampEnabledLoc, enabled, ShaderUniformDataType.Float);
    }

    static unsafe void BindMeshShader(Shader shader, bool lit)
    {
        shader.Locs[(int)ShaderLocationIndex.VertexPosition] =
            Raylib.GetShaderLocationAttrib(shader, "vertexPosition");
        shader.Locs[(int)ShaderLocationIndex.MatrixMvp] = Raylib.GetShaderLocation(shader, "mvp");
        if (!lit)
            return;
        shader.Locs[(int)ShaderLocationIndex.VertexTexcoord01] =
            Raylib.GetShaderLocationAttrib(shader, "vertexTexCoord");
        shader.Locs[(int)ShaderLocationIndex.VertexTexcoord02] =
            Raylib.GetShaderLocationAttrib(shader, "vertexTexCoord2");
        shader.Locs[(int)ShaderLocationIndex.VertexNormal] =
            Raylib.GetShaderLocationAttrib(shader, "vertexNormal");
        shader.Locs[(int)ShaderLocationIndex.VertexColor] =
            Raylib.GetShaderLocationAttrib(shader, "vertexColor");
        shader.Locs[(int)ShaderLocationIndex.MatrixModel] =
            Raylib.GetShaderLocation(shader, "matModel");
    }

    static unsafe void BindColorShader(Shader shader)
    {
        shader.Locs[(int)ShaderLocationIndex.VertexPosition] =
            Raylib.GetShaderLocationAttrib(shader, "vertexPosition");
        shader.Locs[(int)ShaderLocationIndex.VertexColor] =
            Raylib.GetShaderLocationAttrib(shader, "vertexColor");
        shader.Locs[(int)ShaderLocationIndex.MatrixMvp] = Raylib.GetShaderLocation(shader, "mvp");
    }

    static unsafe void BindScreenShader(Shader shader)
    {
        shader.Locs[(int)ShaderLocationIndex.VertexPosition] =
            Raylib.GetShaderLocationAttrib(shader, "vertexPosition");
        shader.Locs[(int)ShaderLocationIndex.VertexTexcoord01] =
            Raylib.GetShaderLocationAttrib(shader, "vertexTexCoord");
        shader.Locs[(int)ShaderLocationIndex.VertexColor] =
            Raylib.GetShaderLocationAttrib(shader, "vertexColor");
        shader.Locs[(int)ShaderLocationIndex.MatrixMvp] = Raylib.GetShaderLocation(shader, "mvp");
    }

    void BindSkyUniforms()
    {
        _resolutionLoc = Raylib.GetShaderLocation(_sky, "resolution");
        _camPosLoc = Raylib.GetShaderLocation(_sky, "camPos");
        _camForwardLoc = Raylib.GetShaderLocation(_sky, "camForward");
        _camRightLoc = Raylib.GetShaderLocation(_sky, "camRight");
        _camUpLoc = Raylib.GetShaderLocation(_sky, "camUp");
        _tanHalfFovLoc = Raylib.GetShaderLocation(_sky, "tanHalfFov");
        _skySunLoc = Raylib.GetShaderLocation(_sky, "sunDir");
        _planetRadiusLoc = Raylib.GetShaderLocation(_sky, "planetRadius");
        _seaLevelLoc = Raylib.GetShaderLocation(_sky, "seaLevel");
        _boundingRadiusLoc = Raylib.GetShaderLocation(_sky, "boundingRadius");
        _glowLoc = Raylib.GetShaderLocation(_sky, "glowStrength");
        _paletteLoc = Raylib.GetShaderLocation(_sky, "paletteIndex");
    }

    static Shader LoadDesktop(string vertexName, string fragmentName)
    {
        string vert = "#version 330\n" + Read(vertexName);
        string frag = "#version 330\n" + Read(fragmentName);
        return Raylib.LoadShaderFromMemory(vert, frag);
    }

    static Shader LoadWeb(string vertexName, string fragmentName) =>
        Raylib.LoadShaderFromMemory(Read(vertexName), Read(fragmentName));

    static Texture2D LoadPng(string name)
    {
        byte[] bytes = ReadBytes(name);
        Image image = Raylib.LoadImageFromMemory(".png", bytes);
        if (image.Width < 2 || image.Height < 2)
            throw new InvalidOperationException($"Texture {name} failed to decode ({image.Width}x{image.Height}).");
        Texture2D texture = Raylib.LoadTextureFromImage(image);
        Raylib.UnloadImage(image);
        if (texture.Id == 0)
            throw new InvalidOperationException($"Texture {name} failed to upload.");
        Raylib.SetTextureFilter(texture, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(texture, TextureWrap.Clamp);
        return texture;
    }

    static string Read(string name)
    {
        string resource = "MarchingCubes.Features.Rendering.Shaders." + name;
        Assembly asm = typeof(TerrainRenderer).Assembly;
        using Stream? stream = asm.GetManifestResourceStream(resource);
        if (stream is null)
            throw new InvalidOperationException($"Missing shader resource '{resource}'.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    static byte[] ReadBytes(string name)
    {
        string resource = "MarchingCubes.Features.Rendering.Textures." + name;
        Assembly asm = typeof(TerrainRenderer).Assembly;
        using Stream? stream = asm.GetManifestResourceStream(resource);
        if (stream is null)
            throw new InvalidOperationException($"Missing texture resource '{resource}'.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
