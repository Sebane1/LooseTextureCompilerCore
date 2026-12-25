using FFXIVLooseTextureCompiler.Export;
using LooseTextureCompilerCore;
using Newtonsoft.Json;

namespace FFXIVLooseTextureCompiler.PathOrganization {
    public class TextureSet {
        public static string GroupLocalization = "Group";
        private string _textureSetName = "";
        private string _groupName = "";

        private string _baseTexture = "";
        private string _baseUV = "";
        private List<string> _baseOverlays = new List<string>();
        private List<string> _baseOverlayUVs = new List<string>();
        private List<System.Numerics.Vector4> _baseOverlayTints = new List<System.Numerics.Vector4>();
        private List<int> _baseOverlayBlendModes = new List<int>();
        private List<float> _baseOverlaySkinToneMasks = new List<float>();
        private int _baseBlendMode = 0;
        private System.Numerics.Vector4 _baseTint = System.Numerics.Vector4.One;
        private float _baseSkinToneMask = 1f;
        private string _normal = "";
        private string _normalUV = "";
        private List<string> _normalOverlays = new List<string>();
        private List<string> _normalOverlayUVs = new List<string>();
        private string _mask = "";
        private string _maskUV = "";
        private List<string> _maskOverlays = new List<string>();
        private List<string> _maskOverlayUVs = new List<string>();

        private string _internalBasePath = "";
        private string _internalNormalPath = "";
        private string _internalMaskPath = "";
        private string _normalMask = "";
        private bool _notAPlayableItem = false;
        private string _glow = "";
        private string _glowUV = "";
        private List<string> _glowOverlays = new List<string>();
        private List<string> _glowOverlayUVs = new List<string>();
        private List<System.Numerics.Vector4> _glowOverlayTints = new List<System.Numerics.Vector4>();
        private List<int> _glowOverlayBlendModes = new List<int>();
        private int _glowBlendMode = 0;
        private System.Numerics.Vector4 _glowTint = System.Numerics.Vector4.One;

        private bool _ignoreNormalGeneration;
        private bool _ignoreMaskGeneration;
        private bool _invertNormalGeneration;
        private bool _invertNormalAlpha;
        private bool _omniExportMode;
        private bool _usesScales;

        private int _skinType = 0;
        private BackupTexturePaths _backupTexturePaths;
        public bool IsChildSet {
            get {
                return (TextureSetName ?? "").Contains("[IsChild]");
            }
        }

        List<TextureSet> _childSets = new List<TextureSet>();
        private string _normalCorrection = "";
        private string _material;
        private string _internalMaterialPath;

        Dictionary<string, ulong> _hashes = new Dictionary<string, ulong>();

        public string TextureSetName { get => _textureSetName ?? ""; set => _textureSetName = value ?? ""; }

        #region Obsolete Properties 
        [Obsolete("This property is only here for backwards compatibility, please use TextureSetName instead.")]
        /// <summary>
        /// This only exists for backwards compatibility
        /// </summary>
        public string MaterialSetName { set => _textureSetName = value; }

        [Obsolete("This property is only here for backwards compatibility, please use GroupName instead.")]
        /// <summary>
        /// This only exists for backwards compatibility
        /// </summary>
        public string MaterialGroupName { set => _groupName = value; }

        [Obsolete("This property is only here for backwards compatibility, please use Mask instead.")]
        /// <summary>
        /// This only exists for backwards compatibility
        /// </summary>
        public string Multi { set => Mask = value; }

        [Obsolete("This property is only here for backwards compatibility, please use InternalMaskPath instead.")]
        /// <summary>
        /// This only exists for backwards compatibility
        /// </summary>
        public string InternalMultiPath { set => InternalMaskPath = value; }
        [Obsolete("This property is only here for backwards compatibility, please use InternalMaskPath instead.")]
        /// <summary>
        /// This only exists for backwards compatibility
        /// </summary>
        public string InternalDiffusePath { set => InternalBasePath = value; }

        [Obsolete("This property is only here for backwards compatibility, please use IgnoreMaskGeneration instead.")]
        /// <summary>
        /// This only exists for backwards compatibility
        /// </summary>
        public bool IgnoreMultiGeneration { set => IgnoreMaskGeneration = value; }


        [Obsolete("This property is only here for backwards compatibility, please use Base instead.")]
        /// <summary>
        /// This only exists for backwards compatibility
        /// </summary>
        public string Diffuse { set => _baseTexture = value; }
        #endregion


        public string Base { get { if (_baseTexture == null) { _baseTexture = ""; } return _baseTexture; } set => _baseTexture = value; }
        public string BaseUV { get { if (_baseUV == null) { _baseUV = ""; } return _baseUV; } set => _baseUV = value; }
        public string Normal { get { if (_normal == null) { _normal = ""; } return _normal; } set => _normal = value; }
        public string NormalUV { get { if (_normalUV == null) { _normalUV = ""; } return _normalUV; } set => _normalUV = value; }
        public string Mask { get { if (_mask == null) { _mask = ""; } return _mask; } set => _mask = value; }
        public string MaskUV { get { if (_maskUV == null) { _maskUV = ""; } return _maskUV; } set => _maskUV = value; }
        public string NormalMask { get { if (_normalMask == null) { _normalMask = ""; } return _normalMask; } set => _normalMask = value; }
        public string Material { get { if (_material == null) { _material = ""; } return _material; } set => _material = value; }


        public string Glow {
            get {
                if (_glow == null) {
                    _glow = "";
                }
                return _glow;
            }
            set {
                _glow = value;
            }
        }
        public string GlowUV { get { if (_glowUV == null) { _glowUV = ""; } return _glowUV; } set => _glowUV = value; }
        public string InternalBasePath {
            get {
                return _internalBasePath == null ? _internalBasePath = "" : _internalBasePath;
            }
            set => _internalBasePath = value;
        }
        public string InternalNormalPath {
            get {
                return _internalNormalPath == null ? _internalNormalPath = "" : _internalNormalPath;
            }
            set => _internalNormalPath = value;
        }
        public string InternalMaskPath {
            get {
                return _internalMaskPath == null ? _internalMaskPath = "" : _internalMaskPath;
            }
            set => _internalMaskPath = value;
        }
        public string InternalMaterialPath {
            get {
                return _internalMaterialPath == null ? _internalMaterialPath = "" : _internalMaterialPath;
            }
            set => _internalMaterialPath = value;
        }

        public string GroupName {
            get {
                if (string.IsNullOrEmpty(_groupName)) {
                    _groupName = TextureSetName;
                }
                return _groupName ?? "";
            }
            set => _groupName = value ?? "";
        }

        public bool IgnoreMaskGeneration { get => _ignoreMaskGeneration; set => _ignoreMaskGeneration = value; }
        public bool IgnoreNormalGeneration { get => _ignoreNormalGeneration; set => _ignoreNormalGeneration = value; }
        public bool OmniExportMode { get => _omniExportMode; set => _omniExportMode = value; }
        public List<TextureSet> ChildSets { get => _childSets; set => _childSets = value; }
        [JsonIgnore]
        public BackupTexturePaths BackupTexturePaths { get => _backupTexturePaths; set => _backupTexturePaths = value; }
        public string NormalCorrection { get => _normalCorrection; set => _normalCorrection = value; }
        public bool InvertNormalGeneration { get => _invertNormalGeneration; set => _invertNormalGeneration = value; }
        public int SkinType { get => _skinType; set => _skinType = value; }
        public bool UsesScales { get => _usesScales; set => _usesScales = value; }
        public bool InvertNormalAlpha { get => _invertNormalAlpha; set => _invertNormalAlpha = value; }
        public List<string> BaseOverlays { get { if (_baseOverlays == null) { _baseOverlays = new List<string>(); } return _baseOverlays; } set => _baseOverlays = value; }
        public List<string> BaseOverlayUVs { get { if (_baseOverlayUVs == null) { _baseOverlayUVs = new List<string>(); } return _baseOverlayUVs; } set => _baseOverlayUVs = value; }
        public List<System.Numerics.Vector4> BaseOverlayTints { get { if (_baseOverlayTints == null) { _baseOverlayTints = new List<System.Numerics.Vector4>(); } return _baseOverlayTints; } set => _baseOverlayTints = value; }
        public List<int> BaseOverlayBlendModes { get { if (_baseOverlayBlendModes == null) { _baseOverlayBlendModes = new List<int>(); } return _baseOverlayBlendModes; } set => _baseOverlayBlendModes = value; }
        public List<float> BaseOverlaySkinToneMasks { get { if (_baseOverlaySkinToneMasks == null) { _baseOverlaySkinToneMasks = new List<float>(); } return _baseOverlaySkinToneMasks; } set => _baseOverlaySkinToneMasks = value; }
        public int BaseBlendMode { get => _baseBlendMode; set => _baseBlendMode = value; }
        public System.Numerics.Vector4 BaseTint { get => _baseTint; set => _baseTint = value; }
        public float BaseSkinToneMask { get => _baseSkinToneMask; set => _baseSkinToneMask = value; }
        public List<string> NormalOverlays { get { if (_normalOverlays == null) { _normalOverlays = new List<string>(); } return _normalOverlays; } set => _normalOverlays = value; }
        public List<string> NormalOverlayUVs { get { if (_normalOverlayUVs == null) { _normalOverlayUVs = new List<string>(); } return _normalOverlayUVs; } set => _normalOverlayUVs = value; }
        public List<string> MaskOverlays { get { if (_maskOverlays == null) { _maskOverlays = new List<string>(); } return _maskOverlays; } set => _maskOverlays = value; }
        public List<string> MaskOverlayUVs { get { if (_maskOverlayUVs == null) { _maskOverlayUVs = new List<string>(); } return _maskOverlayUVs; } set => _maskOverlayUVs = value; }
        public List<string> GlowOverlays { get { if (_glowOverlays == null) { _glowOverlays = new List<string>(); } return _glowOverlays; } set => _glowOverlays = value; }
        public List<string> GlowOverlayUVs { get { if (_glowOverlayUVs == null) { _glowOverlayUVs = new List<string>(); } return _glowOverlayUVs; } set => _glowOverlayUVs = value; }
        public List<System.Numerics.Vector4> GlowOverlayTints { get { if (_glowOverlayTints == null) { _glowOverlayTints = new List<System.Numerics.Vector4>(); } return _glowOverlayTints; } set => _glowOverlayTints = value; }
        public List<int> GlowOverlayBlendModes { get { if (_glowOverlayBlendModes == null) { _glowOverlayBlendModes = new List<int>(); } return _glowOverlayBlendModes; } set => _glowOverlayBlendModes = value; }
        public int GlowBlendMode { get => _glowBlendMode; set => _glowBlendMode = value; }
        public System.Numerics.Vector4 GlowTint { get => _glowTint; set => _glowTint = value; }
        private string _finalBaseOverride = null;
        public string FinalBase { get => _finalBaseOverride ?? CreateFinalBasePath(); set => _finalBaseOverride = value; }
        private string _finalNormalOverride = null;
        public string FinalNormal { get => _finalNormalOverride ?? CreateFinalNormalPath(); set => _finalNormalOverride = value; }
        private string _finalMaskOverride = null;
        public string FinalMask { get => _finalMaskOverride ?? CreateFinalMaskPath(); set => _finalMaskOverride = value; }
        private string _finalGlowOverride = null;
        public string FinalGlow { get => _finalGlowOverride ?? CreateFinalGlowPath(); set => _finalGlowOverride = value; }
        public Dictionary<string, ulong> Hashes { get => _hashes; set => _hashes = value; }
        public bool NotAPlayableItem { get => _notAPlayableItem; set => _notAPlayableItem = value; }

        private int _cleanupVersion = 0;

        public override string ToString() {
            return _textureSetName + (GroupName != _textureSetName ? " | " + GroupLocalization + $"({_groupName})" : "");
        }

        public string CreateFinalBasePath() {
            if (IsChildSet) {
                return _baseTexture;
            }
            string path = !string.IsNullOrEmpty(_baseTexture) ? _baseTexture : (_baseOverlays.Count > 0 ? _baseOverlays[0] : "");
            if (!string.IsNullOrEmpty(path)) {
                return GetCachePath(path, _baseOverlays);
            }
            return "";
        }
        public string CreateFinalNormalPath() {
            if (IsChildSet) {
                return _normal;
            }
            string path = !string.IsNullOrEmpty(_normal) ? _normal : (_normalOverlays.Count > 0 ? _normalOverlays[0] : "");
            if (!string.IsNullOrEmpty(path)) {
                return GetCachePath(path, _normalOverlays);
            }
            return "";
        }
        public string CreateFinalMaskPath() {
            if (IsChildSet) {
                return _mask;
            }
            string path = !string.IsNullOrEmpty(_mask) ? _mask : (_maskOverlays.Count > 0 ? _maskOverlays[0] : "");
            if (!string.IsNullOrEmpty(path)) {
                return GetCachePath(path, _maskOverlays);
            }
            return "";
        }
        public string CreateFinalGlowPath() {
            if (IsChildSet) {
                return _glow;
            }
            string path = !string.IsNullOrEmpty(_glow) ? _glow : (_glowOverlays.Count > 0 ? _glowOverlays[0] : "");
            if (!string.IsNullOrEmpty(path)) {
                return GetCachePath(path, _glowOverlays);
            }
            return "";
        }
        private string GetCachePath(string path, List<string> overlays)
        {
            string extension = FFXIVLooseTextureCompiler.ImageProcessing.UVTransferMap.UseGPUAcceleration ? ".raw" : ".png";
            string prefix = (FFXIVLooseTextureCompiler.ImageProcessing.UVTransferMap.UseGPUAcceleration && PathOrganization.UniversalTextureSetCreator.UseMemoryCache) ? "memory:\\" : "";
            string baseDir = path.StartsWith("memory:\\", StringComparison.OrdinalIgnoreCase) ? "" : (Path.GetDirectoryName(path) ?? "");
            return prefix + Path.Combine(baseDir, LtcUtility.CreateIdentifier(path, overlays) + "_temp" + extension);
        }
        public void CancelCleanup() {
            _cleanupVersion++;
        }
        public void CleanTempFiles() {
            _cleanupVersion++;
            int currentVersion = _cleanupVersion;
            Task.Run(() => {
                Thread.Sleep(20000);
                if (_cleanupVersion != currentVersion) return;
                try {
                    if (FinalBase.Contains("_temp") && FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(FinalBase)) {
                        File.Delete(FinalBase);
                    }
                    if (FinalNormal.Contains("_temp") && FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(FinalNormal)) {
                        File.Delete(FinalNormal);
                    }
                    if (FinalMask.Contains("_temp") && FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(FinalMask)) {
                        File.Delete(FinalMask);
                    }
                    if (FinalGlow.Contains("_temp") && FFXIVLooseTextureCompiler.ImageProcessing.TexIO.Exists(FinalGlow)) {
                        File.Delete(FinalGlow);
                    }
                } catch {

                }
            });
        }
    }
}



