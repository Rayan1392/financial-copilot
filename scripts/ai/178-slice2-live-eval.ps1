<#
.SYNOPSIS
  Feature 178 slice 2 (AC-12): asks a running Sapio API each question of a file and prints how it was understood.

.DESCRIPTION
  FOR THE OWNER ONLY. Each question is one real chat turn: it calls the configured AI model (interpretation, and the
  question rewrite when the first try is not understood) and charges the API key's account. The agent never runs it.

  Per question it prints: capability, outcome, reason, the rewrite («پرسش را این‌طور فهمیدم»), the symbol correction,
  the credits charged and the model tokens of the turn. The same rows are written to a CSV next to the questions file.

.EXAMPLE
  $env:SAPIO_API_KEY = '<key of a test account>'
  ./scripts/ai/178-slice2-live-eval.ps1 -BaseUrl http://localhost:5074

.NOTES
  The API key is read from SAPIO_API_KEY and is never written to the output. Run against a local or staging API.
#>
param(
    [string]$BaseUrl = 'http://localhost:5074',
    [string]$QuestionsFile = (Join-Path $PSScriptRoot '178-slice2-questions.txt'),
    [int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($env:SAPIO_API_KEY)) {
    throw 'Set SAPIO_API_KEY to the API key of a test account first.'
}

$questions = Get-Content -LiteralPath $QuestionsFile -Encoding UTF8 |
    ForEach-Object { $_.Trim() } |
    Where-Object { $_ -and -not $_.StartsWith('#') }

$rows = foreach ($question in $questions) {
    $body = @{ message = $question } | ConvertTo-Json -Compress
    $started = Get-Date
    try {
        $answer = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/ai/v1/query" `
            -Headers @{ 'X-Api-Key' = $env:SAPIO_API_KEY } `
            -ContentType 'application/json; charset=utf-8' `
            -Body ([System.Text.Encoding]::UTF8.GetBytes($body)) `
            -TimeoutSec $TimeoutSeconds
        $error_ = $null
    }
    catch {
        $answer = $null
        $error_ = $_.Exception.Message
    }
    $elapsed = [int]((Get-Date) - $started).TotalMilliseconds

    [pscustomobject]@{
        Question    = $question
        Capability  = $answer.semanticCapabilityCode
        Outcome     = $answer.outcome
        Reason      = $answer.outcomeReasonCode
        Rewritten   = $answer.questionRewrite.rewritten
        Correction  = if ($answer.entityCorrection) { "$($answer.entityCorrection.typed) => $($answer.entityCorrection.symbol)" } else { $null }
        Buttons     = (@($answer.suggestedActions) | Where-Object { $_.kind -eq 'ChooseEntity' } | ForEach-Object { $_.label }) -join ' | '
        Credits     = $answer.usage.creditsCharged
        Operation   = $answer.usage.operationCode
        Tokens      = $answer.usage.totalTokens
        Ms          = $elapsed
        Error       = $error_
    }
}

$rows | Format-Table -AutoSize -Wrap
$csv = [System.IO.Path]::ChangeExtension($QuestionsFile, ".result-$(Get-Date -Format yyyyMMdd-HHmm).csv")
$rows | Export-Csv -LiteralPath $csv -NoTypeInformation -Encoding UTF8
Write-Host "Written: $csv"
