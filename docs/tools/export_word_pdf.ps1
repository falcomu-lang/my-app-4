param(
    [string]$ExportsDirectory = (Join-Path $PSScriptRoot '..\exports'),
    [ValidateSet('USER_MANUAL', 'SYSTEM_SPECIFICATION')]
    [string[]]$DocumentStem = @('USER_MANUAL', 'SYSTEM_SPECIFICATION')
)
$ErrorActionPreference = 'Stop'
$resolvedExports = (Resolve-Path -LiteralPath $ExportsDirectory).Path
$wordForDocumentation = $null
try {
    $wordForDocumentation = New-Object -ComObject Word.Application
    $wordForDocumentation.Visible = $false
    $wordForDocumentation.DisplayAlerts = 0
    foreach ($stem in $DocumentStem) {
        $documentForExport = $null
        try {
            $sourceDocumentPath = Join-Path $resolvedExports ($stem + '.docx')
            $outputPdfPath = Join-Path $resolvedExports ($stem + '.pdf')
            $documentForExport = $wordForDocumentation.Documents.Open($sourceDocumentPath, $false, $true, $false)
            $documentForExport.ExportAsFixedFormat($outputPdfPath, 17)
            Write-Output $outputPdfPath
        }
        finally {
            if ($null -ne $documentForExport) {
                $documentForExport.Close(0)
                [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($documentForExport)
            }
        }
    }
}
finally {
    if ($null -ne $wordForDocumentation) {
        $wordForDocumentation.Quit(0)
        [void][System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($wordForDocumentation)
    }
}
