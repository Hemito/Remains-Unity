#requires -Version 7.0
param([string]$Build = (Join-Path $PSScriptRoot '../Builds/WindowsRelease'))
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path -LiteralPath $Build).Path
$data = Join-Path $root 'Remains_Data'
$streaming = Join-Path $data 'StreamingAssets'
$issues = [Collections.Generic.List[string]]::new()

foreach ($file in 'Remains.exe','UnityPlayer.dll','Remains_Data/Managed/Assembly-CSharp.dll',
                  'Remains_Data/Managed/Remains.RoomFormat.dll','Remains_Data/StreamingAssets/VectorArt/package.json') {
    if (!(Test-Path -LiteralPath (Join-Path $root $file) -PathType Leaf)) { throw "Missing $file" }
}
foreach ($file in Get-ChildItem -LiteralPath $root -Force -Recurse -File) {
    if ($file.Name -in 'steam_appid.txt','steam_api.dll','steam_api64.dll','load-order.json' -or
        $file.Name -match '^(Facepunch[.]Steamworks|Steamworks[.]NET|Unity[.]VisualScripting|Telepathy[.]dll|SimpleWebTransport[.]dll|Edgegap[.]dll)' -or
        $file.Extension -in '.lua','.ps1','.bat','.cmd') {
        $issues.Add("Unexpected file: $($file.FullName)")
    }
}
foreach ($name in 'Mods','LocalizationMods') {
    if (Test-Path -LiteralPath (Join-Path $streaming $name)) { $issues.Add("Pack directory: $name") }
}
$settings = Get-Content -Raw -LiteralPath "$streaming/aa/settings.json" | ConvertFrom-Json
if (!$settings.m_DisableCatalogUpdateOnStart -or $settings.m_CatalogLocations.Count -ne 1 -or
    $settings.m_CatalogLocations[0].m_InternalId -cne '{UnityEngine.AddressableAssets.Addressables.RuntimePath}/catalog.bin' -or
    $settings.m_CatalogLocations[0].m_Dependencies.Count -ne 0) {
    $issues.Add('Expected a single local Addressables catalog with startup updates disabled')
}
$bytes = [IO.File]::ReadAllBytes("$streaming/aa/catalog.bin")
if ([Text.Encoding]::ASCII.GetString($bytes) -match 'https?://' -or
    [Text.Encoding]::Unicode.GetString($bytes) -match 'https?://') { $issues.Add('URL in Addressables catalog') }

# Read ECMA-335 metadata without loading or running player assemblies.
$excluded = 'GameplayCodeMods','IGameplayCodeMod','CodeModEntry','LoadedCodeMod','CosmeticContentMods',
            'LoadedCosmeticPack','ModManifest','ModOrder','LocalizationMods','UnityLocalizationModProvider'
foreach ($dll in Get-ChildItem -LiteralPath "$data/Managed" -Filter '*.dll' |
         Where-Object { $_.Name -match '^(Assembly-CSharp|Remains[.])' }) {
    $pe = [System.Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($dll.FullName))
    try {
        $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach ($handle in $md.TypeDefinitions) {
            $type = $md.GetTypeDefinition($handle)
            $name = $md.GetString($type.Name)
            if ($name -in $excluded) { $issues.Add("$($dll.Name) contains $name") }
        }
        foreach ($handle in $md.MemberReferences) {
            $member = $md.GetMemberReference($handle)
            if ($member.Parent.Kind -ne 'TypeReference') { continue }
            $owner = $md.GetTypeReference([System.Reflection.Metadata.TypeReferenceHandle]::op_Explicit($member.Parent))
            $call = $md.GetString($owner.Name) + '.' + $md.GetString($member.Name)
            if ($call -match '^(Assembly[.]Load|AppDomain[.]Load|AssemblyLoadContext[.]Load|Process[.]Start|Application[.]OpenURL|SteamAPI[.]|AssetBundle[.]LoadFrom|Addressables[.](DownloadDependencies|LoadContentCatalog|UpdateCatalogs)|UnityWebRequest[.]Send|Web(Client|Request)[.]|HttpClient[.])') {
                $issues.Add("$($dll.Name) references $call")
            }
        }
        Write-Output "$($dll.Name) SHA256 $((Get-FileHash -LiteralPath $dll.FullName).Hash)"
    } finally { $pe.Dispose() }
}
if ($issues.Count) { throw ($issues -join [Environment]::NewLine) }
Write-Output 'PASS: checked packaged files, local catalog and game assembly metadata.'
