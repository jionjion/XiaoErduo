#Requires -Version 5.1
[CmdletBinding()]
param(
    [string] $OutputDirectory = 'release\native',
    [switch] $Private
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory = Join-Path $root $OutputDirectory
}
$destination = [IO.Path]::GetFullPath($OutputDirectory)
$target = Join-Path $destination 'XiaoErduo.exe'
$work = Join-Path $root "output\work-audit\native-build-$PID"

function Find-RoslynCompiler {
    if ($env:CSC_PATH) {
        return (Get-Item -LiteralPath $env:CSC_PATH).FullName
    }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $vswhere -PathType Leaf) {
        $installs = & $vswhere -all -products '*' -property installationPath
        foreach ($install in $installs) {
            foreach ($version in 'Current', '15.0') {
                $compiler = Join-Path $install "MSBuild\$version\Bin\Roslyn\csc.exe"
                if (Test-Path -LiteralPath $compiler -PathType Leaf) { return $compiler }
            }
        }
    }
    throw 'Install Visual Studio Build Tools with Roslyn (C# 7.3+) or set CSC_PATH to csc.exe.'
}

$compiler = Find-RoslynCompiler
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$assets = Join-Path $PSScriptRoot 'Assets'
$catalogFile = Join-Path $work 'catalog.json'
$promptFile = Join-Path $work 'prompt.txt'
$json = Get-Content -LiteralPath (Join-Path $assets 'catalog.json') -Raw -Encoding UTF8
$catalog = $json | ConvertFrom-Json
$template = Get-Content -LiteralPath (Join-Path $assets 'prompt.txt') -Encoding UTF8
foreach ($token in '{limit}', '{scenes}', '{actions}') {
    if (-not ($template -cmatch [regex]::Escape($token))) { throw "Missing $token in prompt.txt." }
}

# The menu, animations and system prompt share the same catalog.
$scenes = $catalog.scenes
$actions = $catalog.actions
if ($scenes.Count -ne 22 -or $actions.Count -ne 110 -or @($catalog.props.PSObject.Properties).Count -ne $scenes.Count) {
    throw 'Expected 22 scenes, a prop for each scene and 110 actions.'
}
$sceneCounts = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
$actionIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$legacy = 'tap','jump','wave','play','playBow','sleep','run','bone','shy'
$images = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($name in 'body','bone_treat','eyes_closed','eyes_open','head','left_ear','mouth_happy','mouth_idle','right_ear','shadow','tail','toy_ball') {
    [void] $images.Add("layered/$name.png")
}
[void] $images.Add('scenes/snack_biscuit.png')
foreach ($scene in $scenes) {
    $id = $scene.id
    if ($id -cnotmatch '^[A-Za-z][A-Za-z0-9]*$' -or $sceneCounts.ContainsKey($id)) {
        throw "Invalid or duplicate scene ID: $id"
    }
    $sceneCounts.Add($id, 0)
    $prop = $catalog.props.PSObject.Properties[$id]
    if (-not $prop -or $prop.Name -cne $id -or $prop.Value.url -cnotmatch '^(layered|scenes)/([A-Za-z0-9_]+/)*[A-Za-z0-9_]+\.png$') {
        throw "Invalid prop for scene $id."
    }
    [void] $images.Add($prop.Value.url)
}
foreach ($action in $actions) {
    $id = $action.id
    if ($id -cnotmatch '^[A-Za-z][A-Za-z0-9]*$' -or $id -cin $legacy -or -not $actionIds.Add($id)) {
        throw "Invalid or duplicate action ID: $id"
    }
    if (-not $sceneCounts.ContainsKey($action.scene) -or $action.durationMs -lt 2000 -or $action.durationMs -gt 5000) {
        throw "Invalid scene or duration for $id."
    }
    $sceneCounts[$action.scene]++
}
if ($sceneCounts.Values -ne 5) { throw 'Expected five actions per scene.' }

# Keep resource and C# input order deterministic, independent of locale.
[string[]] $paths = $images
[array]::Sort($paths, [StringComparer]::OrdinalIgnoreCase)
[string[]] $sources = [IO.Directory]::GetFiles($PSScriptRoot, '*.cs', [IO.SearchOption]::AllDirectories)
[array]::Sort($sources, [StringComparer]::OrdinalIgnoreCase)
$icon = Join-Path $root 'resources\icon.ico'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$config = Join-Path $root 'config'
$defaults = Join-Path $config 'model.example.json'
$references = 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Web.Extensions',
              'System.Net.Http','System.Xml','System.Configuration','System.Runtime.Serialization','System.Security','Microsoft.CSharp'
$arguments = @(
    '/nologo','/nostdlib+','/langversion:7.3','/optimize+','/platform:x64','/deterministic+','/codepage:65001',
    '/utf8output','/nowarn:0649','/target:winexe'
    '/out:"{0}"' -f $target
    '/win32icon:"{0}"' -f $icon
    '/win32manifest:"{0}"' -f $manifest
    foreach ($reference in $references) {
        '/reference:"{0}\{1}.dll"' -f $framework, $reference
    }
    foreach ($path in $paths) {
        $png = Join-Path $assets "dog\$path"
        if (-not (Test-Path -LiteralPath $png -PathType Leaf)) { throw "Missing image: $png" }
        '/resource:"{0}",dog/{1}' -f $png, $path
    }
    '/resource:"{0}",catalog.json' -f $catalogFile
    '/resource:"{0}",prompt.txt' -f $promptFile
    '/resource:"{0}",app.ico' -f $icon
    '/resource:"{0}",defaults.json' -f $defaults
    foreach ($source in $sources) { '"{0}"' -f $source }
)

[void] [IO.Directory]::CreateDirectory($work)
[void] [IO.Directory]::CreateDirectory($destination)
# Compact only JSON whitespace. Preserve quoted strings, escapes and numeric spellings.
$compact = [regex]::Replace($json, '("(?:[^"\\]|\\.)*")|[ \t\r\n]+', '$1')
[IO.File]::WriteAllText($catalogFile, $compact, [Text.UTF8Encoding]::new($false))
$sceneLines = foreach ($item in $scenes) { "$($item.id)|$($item.label)|$($item.description)" }
$actionLines = foreach ($item in $actions) { "$($item.id)|$($item.scene)|$($item.label)" }
$prompt = ($template -join "`n").Replace('{scenes}', ($sceneLines -join "`n")).Replace('{actions}', ($actionLines -join "`n"))
[IO.File]::WriteAllText($promptFile, $prompt, [Text.UTF8Encoding]::new($false))
$response = Join-Path $work 'compile.rsp'
[IO.File]::WriteAllLines($response, [string[]] $arguments, [Text.UTF8Encoding]::new($true))
& $compiler '/noconfig' "@$response"
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }

# Only examples ship by default. Existing local settings are never overwritten.
$outputConfig = Join-Path $destination 'config'
[void] [IO.Directory]::CreateDirectory($outputConfig)
foreach ($name in 'model.example.json', 'model.aliyun.example.json') {
    Copy-Item -LiteralPath (Join-Path $config $name) -Destination $outputConfig
}
$local = Join-Path $config 'model.local.json'
$privateConfig = Join-Path $outputConfig 'model.local.json'
if ($Private -and (Test-Path -LiteralPath $local -PathType Leaf) -and -not (Test-Path -LiteralPath $privateConfig)) {
    [IO.File]::Copy($local, $privateConfig, $false)
}
if (Test-Path -LiteralPath $privateConfig) {
    Write-Warning 'Output contains private model settings. Do not distribute this directory.'
}
Write-Host "Built $target ($($scenes.Count) scenes, $($actions.Count) actions, $($paths.Count) images, $($sources.Count) sources)"
