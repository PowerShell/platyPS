[CmdletBinding(DefaultParameterSetName = 'Build')]
param(
    [Parameter(ParameterSetName = "Build")]
    [switch] $Clean,

    [Parameter(ParameterSetName = "Build")]
    [ValidateSet("Debug", "Release")]
    [string] $Configuration = "Debug",

    [string] $OutputDir = "$PSScriptRoot/out",

    [Parameter(ParameterSetName = "Test", Mandatory)]
    [switch] $Test,

    [Parameter(ParameterSetName = "Test", Position = 0)]
    [string]$TestPath,

    [Parameter(ParameterSetName = "Test")]
    [string] $XUnitLogPath = "$PSScriptRoot/xunit.tests.xml",

    [Parameter(ParameterSetName = "Test")]
    [string] $PesterLogPath = "$PSScriptRoot/pester.tests.xml",

    [Parameter(ParameterSetName = "Package")]
    [switch]$Package
)

$ModuleName = "Microsoft.PowerShell.PlatyPS"

if ($PSCmdlet.ParameterSetName -eq 'Build') {
    try {

        if ($Clean) {
            if (Test-Path $OutputDir) {
                Write-Verbose -Verbose "Cleaning output directory: $OutputDir"
                Remove-Item -Recurse -path $OutputDir -Force
            }

            $binFolder = "$PSScriptRoot/src/bin"
            if (Test-Path $binFolder) {
                Write-Verbose -Verbose "Cleaning output directory: $binFolder"
                Remove-Item -Recurse -path $binFolder -Force
            }

            $objFolder = "$PSScriptRoot/src/obj"
            if (Test-Path $objFolder) {
                Write-Verbose -Verbose "Cleaning output directory: $objFolder"
                Remove-Item -Recurse -path $objFolder -Force
            }
        }

        Push-Location "$PSScriptRoot/src"
        dotnet build --configuration $Configuration
        if ($LASTEXITCODE -ne 0) {
            throw "Build failure."
        }

        $expectedBuildPath = "./bin/$Configuration/net472/"
        $expectedDllPath = "$expectedBuildPath/${ModuleName}.dll"
        $expectedPdbPath = "$expectedBuildPath/${ModuleName}.pdb"

        if (-not (Test-Path $expectedDllPath)) {
            throw "Build did not succeed."
        }

        $moduleRoot = New-Item -Item Directory -Path "$OutputDir/${ModuleName}" -Force
        $depsFolder = New-Item -Item Directory -Path "$moduleRoot/Dependencies" -Force

        $moduleFiles = "$PSScriptRoot/src/${ModuleName}.psd1", "${PSScriptRoot}/src/${ModuleName}.psm1", "$PSScriptRoot/src/${ModuleName}.Format.ps1xml",$expectedDllPath
        if ($configuration -eq "debug") {
            $moduleFiles += $expectedPdbPath
        }

        $neededAssemblies = "System.Buffers.dll", "System.Memory.dll",
            "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll",
            "Markdig.Signed.dll","YamlDotNet.dll"
        
        $neededAssemblyLocations = $neededAssemblies | ForEach-Object { "${expectedBuildPath}/${_}" }

        Copy-Item -Path $neededAssemblyLocations -Destination $depsFolder -Verbose
        Copy-Item -Path $moduleFiles -Destination $moduleRoot -Verbose
    }
    finally {
        Pop-Location
    }
}
elseif ($PSCmdlet.ParameterSetName -eq 'Test') {
    $pesterTestRoot = "$PSScriptRoot/test/Pester"
    Write-Verbose "Executing Pester tests under $pesterTestRoot" -Verbose

    # Invoke-Pester lost -OutputFormat and -OutputFile in Pester 5; the result file is configured
    # through New-PesterConfiguration instead.
    $pesterPath = if ($TestPath) { $TestPath } else { '.' }

    $sb = "Import-Module -RequiredVersion 6.2.0 Pester
        `$PSModuleAutoloadingPreference = 'none'
        `$env:PSModulePath = '${OutputDir}$([io.path]::PathSeparator)${env:PSModulePath}'
        Import-Module -Name '${ModuleName}' -Force
        Push-Location $pesterTestRoot
        `$config = New-PesterConfiguration
        `$config.Run.Path = '$pesterPath'
        `$config.Run.Exit = `$true
        `$config.TestResult.Enabled = `$true
        `$config.TestResult.OutputFormat = 'NUnitXml'
        `$config.TestResult.OutputPath = '$PesterLogPath'
        Invoke-Pester -Configuration `$config"

    write-verbose -verbose -message "$sb"

    # we need to run on both pwsh and powershell
    $PSEXE = (Get-Process -Id $PID).MainModule.FileName
    Write-Verbose -Verbose -Message ("Running tests on PowerShell Version: " + $PSVersionTable.PSVersion)
    & $PSEXE -noprofile -c "$sb"
    $pesterExitCode = $LASTEXITCODE

    # Pester counts failed tests, failed blocks and failed containers, and the NUnit summary does not
    # carry all three. A failed test is failures="1". A test file that cannot load is errors="1", not
    # a failure. A failed AfterAll is a failed block with no failed test in it, and it appears nowhere
    # in the summary: total="1" failures="0" errors="0". $LASTEXITCODE is the sum of all three, so the
    # exit code is the gate.
    if ($pesterExitCode -ne 0) {
        throw "Pester Tests failed."
    }
}

if ($Package) {
    if (! (Test-Path "$PSScriptRoot/out/Microsoft.PowerShell.PlatyPS")) {
        throw "Module is missing, run build first"
    }

    $moduleDir = Join-Path $OutputDir $ModuleName
    $localRepoName = [guid]::newguid().ToString("N")
    try {
        Register-PSRepository -Name $localRepoName -SourceLocation $PSScriptRoot -PublishLocation $PSScriptRoot -InstallationPolicy Trusted
        Publish-Module -Repository $localRepoName -Path $moduleDir
    }
    finally {
        Unregister-PSRepository -Name $localRepoName -ErrorAction SilentlyContinue
    }
    Get-ChildItem -Path $PSScriptRoot/*.nupkg
}
