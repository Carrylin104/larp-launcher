param([Parameter(Mandatory=$true)][string]$CompiledLauncher,[Parameter(Mandatory=$true)][string]$VerifiedOfficialZip)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$hash=(Get-FileHash -LiteralPath $VerifiedOfficialZip -Algorithm SHA256).Hash
$preview=$hash -eq 'E7E207FEC26BB310BDE473882786E10E3E223BA57E42B1031380293F4B8562E0'
if(!$preview -and $hash -ne '4B8E5AA91FEB90FF199679624EFEF402DC9864D11773533FC7D075D734873BE7'){throw 'Unrecognized sample'}
$root=Join-Path $env:TEMP ('Larp-Capture-'+[Guid]::NewGuid().ToString('N'))
$bin=Join-Path $root 'bin';$game=Join-Path $root 'sample game'
$null=New-Item -ItemType Directory -Path $root,$bin,$game
Set-Content -LiteralPath (Join-Path $game 'game_scarlett_master.exe') -Value 'Inert test text' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $root 'game-dir.txt') -Value $game -Encoding UTF8
$zip=[IO.Compression.ZipFile]::OpenRead($VerifiedOfficialZip)
try{foreach($n in @('launch.ps1','larp.exe')){[IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry("Larp/bin/$n"),(Join-Path $bin $n))}}finally{$zip.Dispose()}
$src=Split-Path -Parent (Resolve-Path -LiteralPath $CompiledLauncher)
$ad='Larp.Home.v130.Stock.ps1';Copy-Item -LiteralPath (Join-Path $src $ad) -Destination $root
$a=[Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $CompiledLauncher).Path)
$t=$a.GetType('LarpLauncher.GameFiles',$true);$g=$t.GetConstructor([type[]]@([string])).Invoke([object[]]@([string]$root))
$options=Join-Path $root 'options.ini'
# Intercept the PowerShell cmdlet; there is no child process, no native runtime call, no GPU/game activity.
function Start-Process {param($FilePath,$ArgumentList,[switch]$NoNewWindow,[switch]$PassThru,$RedirectStandardOutput,$RedirectStandardError)
 $global:LarpFixtureCapture=@{file=$FilePath;args=@($ArgumentList);fps=$env:LARP_FRAME_RATE;out=$RedirectStandardOutput;err=$RedirectStandardError;noMods=$env:LARP_NO_MODS;hook=$env:LARP_FIXTURE_HOOK};throw 'CAPTURED_NOT_EXECUTED'
}
$cases=@(
 @{name='ordinary inherited console';home=$false;s=$false;intro=$false;want='';budget='default';mods=$false},
 @{name='ordinary S with intro';home=$false;s=$true;intro=$true;want='series-s';budget='1048576';mods=$false},
 @{name='home X explicit';home=$true;s=$false;intro=$false;want='series-x';budget='1';mods=$false},
 @{name='home S explicit with intro';home=$true;s=$true;intro=$true;want='series-s';budget='2000';mods=$false},
 @{name='tuned home X without mods';home=$true;s=$false;intro=$true;want='series-x';budget='default';mods=$true},
 @{name='protected ordinary stock';home=$false;s=$false;intro=$false;want='';budget='3200';mods=$false;card=10496},
 @{name='protected home X';home=$true;s=$false;intro=$false;want='series-x';budget='default';mods=$false;card=10496},
 @{name='protected home S with intro and no mods';home=$true;s=$true;intro=$true;want='series-s';budget='1800';mods=$true;card=10496}
)
if($preview){
 $cases=@($cases | Where-Object { !$_.card })
 Set-Content -LiteralPath (Join-Path $root 'user.env') -Value @('LARP_FIXTURE_HOOK=env','LARP_NO_MODS=0') -Encoding ASCII
 Set-Content -LiteralPath (Join-Path $root 'user.ps1') -Value '$env:LARP_FIXTURE_HOOK += " + ps1"' -Encoding ASCII
}
foreach($c in $cases){
 Set-Content -LiteralPath $options -Value @('future_key=keep','frame_rate=40',("stream_budget="+$c.budget)) -Encoding ASCII
 $start=$g.LaunchInfo($false,$c.s,$c.intro,$false,$c.home,$c.mods,$c.card)
 $exe=Join-Path $bin "larp.exe";$hold=Join-Path $root "runtime.sample";[IO.File]::Move($exe,$hold);[IO.File]::WriteAllText($exe,"Not an executable");$global:LarpFixtureCapture=$null
 try{
 if($start.Arguments -match '-EncodedCommand ([A-Za-z0-9+/=]+)$'){
   $ps=[Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($matches[1])); & ([ScriptBlock]::Create($ps))
 }elseif($start.Arguments -match '-File "([^"]+)"(.*)$'){
   $scriptPath=$matches[1];$params=@{};if($matches[2] -match '-SeriesS'){$params.SeriesS=$true};if($start.Arguments -match '-Intro'){$params.Intro=$true};& $scriptPath @params
 }else{throw 'Unrecognized compiled launcher arguments'}
 }catch{if($_.Exception.Message -notlike '*CAPTURED_NOT_EXECUTED*'){throw}}
 [IO.File]::Copy($hold,$exe,$true);[IO.File]::Delete($hold);$r=$global:LarpFixtureCapture;if(!$r){throw 'No cmdlet intercepted'};$argsGot=$r.args; $at=[array]::IndexOf($argsGot,'--console')
 if($c.want){if($at -lt 0 -or $argsGot[$at+1] -ne $c.want){throw 'wrong console'}}elseif($at -ge 0){throw 'forced console at ordinary start'}
 $at=[array]::IndexOf($argsGot,'--stream-budget');if($c.budget -eq 'default'){if($at -ge 0){throw 'unexpected budget'}}elseif($at -lt 0 -or $argsGot[$at+1] -ne $c.budget){throw 'budget not propagated'}
 $at=[array]::IndexOf($argsGot,'--card-budget');$boundary=[array]::IndexOf($argsGot,'--')
 if($c.card){if($at -lt 0 -or $at+1 -ge $boundary -or $argsGot[$at+1] -ne $c.card){throw 'wrong card budget or positioned as a title argument'}}elseif($at -ge 0){throw 'unexpected card budget'}
 if(($argsGot -contains '-skipToIIS') -eq $c.intro -or $r.fps -ne '40' -or $argsGot[1] -ne ('"'+(Join-Path $game 'game_scarlett_master.exe')+'"') -or ($r.noMods -eq '1') -ne $c.mods -or $r.file -ne (Join-Path $bin 'larp.exe')){throw 'environment/intro/quoted title mismatch'}
 if($preview -and $r.hook -ne 'env + ps1'){throw 'user.env or user.ps1 did not run'}
 Write-Output ('PASS CAPTURE '+$c.name)
}
Write-Output ('TOTAL CAPTURES='+$cases.Count+'; runtime never executed.')
