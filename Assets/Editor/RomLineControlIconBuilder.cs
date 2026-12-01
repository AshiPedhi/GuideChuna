using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;

/// <summary>
/// ★XR-ROM 조작 아이콘(2026-11-23 사용자 «아이콘 좋네» · 시안 D:/CoCoChuna_XR-ROM_조작아이콘_시안_V0.2_20261123).
/// 아틀라스 PNG(128px 칸 10개 가로 한 줄 · 12-01 ∞ 칸 추가)로 TextMeshPro 스프라이트 에셋을 만든다 — 컨트롤러UI 글 안에 &lt;sprite name="A" tint=1&gt;로 넣는다.
/// 메뉴 «GuideChuna/XR-ROM 조작 아이콘 스프라이트 만들기» · 브리지 <c>bridge.py menu "GuideChuna/XR-ROM 조작 아이콘 스프라이트 만들기"</c>.
/// 다시 돌리면 같은 에셋을 덮어쓴다(아틀라스만 바꿨을 때). 파괴적 도구 아님 — 이 에셋 하나만 만든다.
/// </summary>
public static class RomLineControlIconBuilder
{
    public const string AtlasPath = "Assets/Resources/RomLine/Icons/control_icons.png";
    public const string AssetPath = "Assets/Resources/RomLine/Icons/ControlIcons.asset";
    /// <summary>아틀라스 칸 순서 = 시안 V0.2 atlas_128.png(왼쪽부터).</summary>
    public static readonly string[] Names = { "trigger", "A", "B", "B_hold", "stick_lr", "stick_ud", "stick_press", "meta_hold", "grip", "meta" };   // ★12-01 meta = 메타 로고(∞ 모양) — 조작 글의 «[∞]»(RomLineView.MetaGlyph). 칸은 끝에만 붙인다(앞 칸 번호가 밀리지 않게)
    private const int Cell = 128;

    [MenuItem("GuideChuna/XR-ROM 조작 아이콘 스프라이트 만들기")]
    public static void Build()
    {
        // 가져오기 설정 — 밉맵 끔(옆 칸 색이 번지지 않게) · 투명 가장자리 · 압축 없음(작은 아이콘이 뭉개지지 않게)
        var imp = AssetImporter.GetAtPath(AtlasPath) as TextureImporter;
        if (imp == null) { Debug.LogError($"[조작 아이콘] ★아틀라스가 없다: {AtlasPath}"); return; }
        imp.textureType = TextureImporterType.Default;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.filterMode = FilterMode.Bilinear;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.npotScale = TextureImporterNPOTScale.None;   // 1152×128(2의 거듭제곱 아님)을 1024로 줄이지 않게 — 줄이면 칸이 어긋난다(11-23 실측)
        imp.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
        if (tex == null || tex.width < Cell * Names.Length) { Debug.LogError($"[조작 아이콘] ★아틀라스 크기가 맞지 않다({(tex != null ? tex.width + "×" + tex.height : "없음")})"); return; }

        var sa = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(AssetPath);
        bool created = sa == null;
        if (created)
        {
            sa = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            AssetDatabase.CreateAsset(sa, AssetPath);
        }
        sa.spriteSheet = tex;
        sa.spriteGlyphTable.Clear();
        sa.spriteCharacterTable.Clear();
        for (int i = 0; i < Names.Length; i++)
        {
            var g = new TMP_SpriteGlyph
            {
                index = (uint)i,
                metrics = new GlyphMetrics(Cell, Cell, 0f, Cell * 0.82f, Cell),   // 글자 기준선 위 82% — 한글 글자와 높이를 맞춘다(기기에서 볼 것)
                glyphRect = new GlyphRect(i * Cell, 0, Cell, Cell),
                scale = 1f,
                atlasIndex = 0,
            };
            sa.spriteGlyphTable.Add(g);
            var c = new TMP_SpriteCharacter(0xFFFE, g) { name = Names[i], scale = 1f };
            sa.spriteCharacterTable.Add(c);
        }

        // 머티리얼 — TMP 스프라이트 셰이더 · 에셋 안에 같이 둔다
        Material mat = sa.material;
        if (mat == null)
        {
            var sh = Shader.Find("TextMeshPro/Sprite");
            if (sh == null) { Debug.LogError("[조작 아이콘] ★TextMeshPro/Sprite 셰이더를 못 찾았다"); return; }
            mat = new Material(sh) { name = "ControlIcons Material" };
            AssetDatabase.AddObjectToAsset(mat, sa);
            sa.material = mat;
        }
        mat.SetTexture(ShaderUtilities.ID_MainTex, tex);
        // ★11-23 실측: 새로 만든 에셋은 m_Version이 비어 UpdateLookupTables가 «옛 형식 변환»(UpgradeSpriteAsset)을 돌다
        //   spriteInfoList가 없어 NullReference — 게다가 그 변환은 표를 지운다 → 지금 형식 표시를 먼저 넣는다.
        var ver = typeof(TMP_SpriteAsset).GetField("m_Version", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (ver != null) ver.SetValue(sa, "1.1.0");
        sa.UpdateLookupTables();
        EditorUtility.SetDirty(sa);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        Debug.Log($"[조작 아이콘] 스프라이트 에셋 {(created ? "만듦" : "다시 만듦")} — {AssetPath} · {Names.Length}칸 · 아틀라스 {tex.width}×{tex.height}");
    }
}
