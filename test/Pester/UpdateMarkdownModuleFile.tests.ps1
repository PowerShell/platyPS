# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe "Update-MarkdownModuleFile tests" {
    BeforeAll {
        $testModule = "testModule"

        # scriptblock for creating modules
        $m2 = {
            function get-thing1 {
                [CmdletBinding()]
                param ([Parameter()][string]$p1)
                END { "p1 is $ps1"}
            }
            function get-thing2 {
                [CmdletBinding()]
                param ([Parameter()][string]$p2)
                END { "p2 is $ps2"}
            }
        }

        $m = new-module -ScriptBlock $m2 -Name $testModule | Import-Module -Pass
        $ch = Get-Command -module $testModule | New-CommandHelp
        New-MarkdownCommandHelp -withModulePage -module $m -outputfolder ${testDrive}
        $mf = Import-MarkdownModuleFile "${testDrive}/testModule/testModule.md"
        $mfDescription = "This is a test description for a module file"
        $mf.Description = $mfDescription
        $mf.Metadata['ms.date'] = "01/01/2002"
        # $null = $mf | Export-MarkdownModuleFile -outputfolder "${testDrive}/testModule" -Force
        $null = $mf | Export-MarkdownModuleFile -outputfolder "${testDrive}" -Force
        remove-module $testModule
    }

    Context "General Tests" {
        BeforeAll {
            $testDirectory = Join-Path $TESTDRIVE generaltests
            New-Item -ItemType Directory -Path $testDirectory
            $getdateCH = Import-MarkdownCommandHelp "${PSScriptRoot}/assets/get-date.md"
            $modFilePath = Copy-Item -PassThru -Path "${PSScriptRoot}/assets/Microsoft.PowerShell.Utility.md" -Destination $testDirectory
        }

        It "will not update a module file when -WhatIf is used" {
            $getdateCH | Update-MarkdownModuleFile -Path $modFilePath -WhatIf
            (Get-Item $modFilePath).Length | Should -Be $modFilePath.Length
        }

        It "will update a module file when -WhatIf is not used" {
            $getdateCH | Update-MarkdownModuleFile -Path $modFilePath
            (Get-Item $modFilePath).Length | Should -Not -Be $modFilePath.Length
        }

        It "Will have the new content in the module file" {
            $mf = Import-MarkdownModuleFile -Path $modFilePath
            $mf.CommandGroups.Commands.Count | Should -Be 1
        }
    }

    It 'updates explicit help metadata and retains it on later updates' {
        $path = Join-Path $TestDrive 'metadata-update.md'
        Copy-Item -LiteralPath "$PSScriptRoot/assets/Microsoft.PowerShell.Utility.md" -Destination $path
        $commandHelp = Import-MarkdownCommandHelp "$PSScriptRoot/assets/get-date.md"

        Update-MarkdownModuleFile -Path $path -CommandHelp $commandHelp -NoBackup -Force `
            -HelpInfoUri 'https://example.org/updated-help' -HelpVersion '2.0.0'
        $updated = Import-MarkdownModuleFile -Path $path
        $updated.Metadata['HelpInfoUri'] | Should -Be 'https://example.org/updated-help'
        $updated.Metadata['Help Version'] | Should -Be '2.0.0'

        Update-MarkdownModuleFile -Path $path -CommandHelp $commandHelp -NoBackup -Force
        $retained = Import-MarkdownModuleFile -Path $path
        $retained.Metadata['HelpInfoUri'] | Should -Be 'https://example.org/updated-help'
        $retained.Metadata['Help Version'] | Should -Be '2.0.0'
    }

    Context "Setup tests" {
        BeforeAll {
            $lmf = Import-MarkdownModuleFile "${testDrive}/testModule/testModule.md"
        }

        It "the Module file is properly created with property '<name>'" -TestC @(
            @{ Name = "module description"; Observed = $lmf.Description; Expected = $mfDescription }
            @{ Name = "Command Group Count"; Observed = $lmf.CommandGroups.Count; Expected = 1 }
            @{ Name = "Command Count"; Observed = $lmf.CommandGroups[0].Commands.Count; Expected = 2 }
            @{ Name = "Command 1 description"; Observed = $lmf.CommandGroups[0].Commands[0].Description; Expected = "{{ Fill in the Synopsis }}" }
            @{ Name = "Command 2 description"; Observed = $lmf.CommandGroups[0].Commands[1].Description; Expected = "{{ Fill in the Synopsis }}" }
            @{ Name = "ms.data metadata"; Observed = $lmf.Metadata['ms.date']; Expected = '01/01/2002' }
            ) {
            param ($name, $observed, $expected)
            $observed | Should -Be $expected

        }
    }

    Context "Update tests" {
        BeforeAll {
            $d1 = "get-thing1 description"
            $d2 = "get-thing2 description"
            $ch[0].Synopsis = $d1
            $ch[1].Synopsis = $d2
            $p = Update-MarkdownModuleFile -Path "${testDrive}/testModule/testModule.md" -Command $ch
            $lmf = Import-MarkdownModuleFile -Path $p.FullName
            $moduleFilePath = "${testDrive}/testModule/testModule.md"
            $moduleFileBackupPath = "${testDrive}/testModule/testModule.md.bak"
        }

        It "Creates a backup file" {
            $moduleFileBackupPath | Should -Exist
        }

        It "Properly updates the module file property '<name>'" -TestC @(
            @{ Name = "Module Description"; Observed = $lmf.Description; Expected = $mfDescription }
            @{ Name = "First command description"; Observed = $lmf.CommandGroups[0].Commands[0].Description; Expected = $d1 }
            @{ Name = "Second command description"; Observed = $lmf.CommandGroups[0].Commands[1].Description; Expected = $d2 }
            @{ Name = "Metadata ms.date"; Observed = $lmf.Metadata['ms.date']; Expected = [datetime]::Now.ToString("MM/dd/yyyy")}
        ) {
            param ( $name, $observed, $expected)
            $observed | Should -Be $expected
        }

        It "will produce an error if the backup file already exists" {
            {
                Update-MarkdownModuleFile -Path $moduleFilePath -Command $ch -ErrorAction Stop
            } | Should -Throw -ErrorId "BackupExists,Microsoft.PowerShell.PlatyPS.UpdateMarkdownModuleFileCommand"
        }

        It "will produce an error if the module file exists and -force is not used" {
            {
                Update-MarkdownModuleFile -Path $moduleFilePath -Command $ch -ErrorAction Stop -NoBackup
            } | Should -Throw -ErrorId "ModuleFileExists,Microsoft.PowerShell.PlatyPS.UpdateMarkdownModuleFileCommand"
        }

        It "will update the backup file, when -force is used" {
            $moduleFileInfoReference = (Get-ChildItem $moduleFilePath).LastWriteTime.Ticks
            $backupModuleFileInfoReference = (Get-ChildItem $moduleFileBackupPath).LastWriteTime.Ticks
            Start-Sleep 3
            Update-MarkdownModuleFile -Path $moduleFilePath -Command $ch -ErrorAction Stop -Force
            $observedModuleFileInfo = (Get-ChildItem $moduleFilePath).LastWriteTime.Ticks
            $observedBackupModuleFileInfo = (Get-ChildItem $moduleFileBackupPath).LastWriteTime.Ticks
            $observedModuleFileInfo | Should -BeGreaterThan $moduleFileInfoReference
            $observedBackupModuleFileInfo | Should -BeGreaterOrEqual $backupModuleFileInfoReference
        }

        It "will remove incorrect metadata entry 'HelpUri'" {
            $mf = Import-MarkdownModuleFile -Path $moduleFilePath -ErrorAction Stop
            $mf.Metadata.Contains('HelpUri') | Should -Be $false
        }

        It "will contain correct metadata entry 'HelpInfoUri'" {
            $mf = Import-MarkdownModuleFile -Path $moduleFilePath -ErrorAction Stop
            $mf.Metadata.Contains('HelpInfoUri') | Should -Be $true
        }
    }
}
