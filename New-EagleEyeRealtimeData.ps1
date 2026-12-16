[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Source,[Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
$originalHash='2F410CDEBC71776C67B3C937E308E679E772065F7C3D85ABA41B7C4FEA0D2716'
if((Get-FileHash -LiteralPath $Source).Hash -ne $originalHash){throw 'Inna wersja Non Slow Motion Dead Eye. Nie wprowadzono zmian.'}
if(Test-Path -LiteralPath $Destination){throw 'Wskaz nowy plik docelowy.'}
$bytes=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Source).Path)
# A single-byte encoding keeps byte offsets and leaves the rest of the author's file unchanged.
$encoding=[Text.Encoding]::GetEncoding(28591)
$text=$encoding.GetString($bytes)
$pattern='(?s)<Name>sat_eagle_eye</Name>(?:(?!</Item>).)*?<UNK_MEMBER_0x6D511F20 value="(?<scale>0\.40000000)"'
$hits=[regex]::Matches($text,$pattern)
if($hits.Count -ne 1){throw 'Nie znaleziono jednej oczekiwanej wartosci Eagle Eye.'}
$edit=$hits[0].Groups['scale']
$next=$text.Substring(0,$edit.Index)+'1.00000000'+$text.Substring($edit.Index+$edit.Length)
$before=[xml]$text.TrimStart([char]0xEF,[char]0xBB,[char]0xBF)
$after=[xml]$next.TrimStart([char]0xEF,[char]0xBB,[char]0xBF)
$old=($before.CPlayerSpecialAbilityManager.specialAbilities.Item | Where-Object Name -eq 'sat_eagle_eye')
$new=($after.CPlayerSpecialAbilityManager.specialAbilities.Item | Where-Object Name -eq 'sat_eagle_eye')
if($old.ActivationFx -ne 'EAGLEEYE' -or $new.ActivationFx -ne 'EAGLEEYE' -or $new.UNK_MEMBER_0x6D511F20.value -ne '1.00000000'){throw 'Nieoczekiwany wynik transformacji.'}
[IO.File]::WriteAllBytes($Destination,$encoding.GetBytes($next))
Get-FileHash -LiteralPath $Destination | Select-Object -ExpandProperty Hash