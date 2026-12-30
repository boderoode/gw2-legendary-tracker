param([string]$CacheFolder = (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())))
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
New-Item -ItemType Directory -Force $CacheFolder | Out-Null
function Get-AchievementPage([string]$Name, [string]$Endpoint) {
    $file = Join-Path $CacheFolder $Name
    if (!(Test-Path -LiteralPath $file)) {
        Invoke-WebRequest -UseBasicParsing "https://api.guildwars2.com/v2/achievements$Endpoint" -OutFile $file
    }
    (Get-Content -Raw -Encoding UTF8 $file | ConvertFrom-Json) | ForEach-Object { $_ }
}
$ids = Get-AchievementPage 'ids.txt' ''
$all = foreach ($i in 0..([Math]::Ceiling($ids.Count / 200) - 1)) {
    Get-AchievementPage "$i.json" "?page=$i&page_size=200&lang=en"
}
if (Compare-Object ($ids | Sort-Object) ($all.id | Sort-Object)) { throw 'Incomplete API snapshot. Retry in a fresh cache.' }
$categories = Get-AchievementPage 'categories.txt' '/categories?ids=all&lang=en'
$categoryIds = ($categories | Where-Object name -eq 'Mastery Insights').achievements
$insights = $all | Where-Object { $_.id -in $categoryIds -or $_.name -match ' Insight:' -or $_.requirement -match 'mastery insight' }
if ($insights.Count -lt 291 -or ($categoryIds | Where-Object { $_ -notin $insights.id })) { throw 'Incomplete Insight list.' }
$lines = foreach ($entry in ($insights | Sort-Object id)) {
    $reward = @($entry.rewards | Where-Object type -eq 'Mastery')
    if ($reward.Count -ne 1 -or $reward[0].id -le 0) { throw "Check reward for $($entry.name)" }
    $zone = switch ($entry.id) {
        6124 { "Dragon's End" }
        2824 { 'Salvation Pass (raid)' }
        default {
            if ($entry.name -notmatch '^(.+) Insight:') { throw "Check location for $($entry.name)" }
            switch ($Matches[1]) {
                'Champions' { 'Dragon Response Missions' }
                'Tower' { "The Wizard's Tower" }
                'Desolation' { 'The Desolation' }
                'Jahai' { 'Jahai Bluffs' }
                'Istan' { 'Domain of Istan' }
                'New Kaineng' { 'New Kaineng City' }
                default { $_ }
            }
        }
    }
    $entry.id, $reward[0].id, $reward[0].region, $zone, $entry.name -join "`t"
}
[IO.File]::WriteAllLines((Join-Path $PSScriptRoot '../src/Gw2LegendaryTracker.Core/Masteries/Insights.tsv'), [string[]]$lines, [Text.UTF8Encoding]::new($false))
Write-Output "$($lines.Count) Insights from $($all.Count) achievements"
