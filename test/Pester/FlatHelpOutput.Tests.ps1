# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'Writing help directly to the output folder' {
    It 'creates Markdown command and module pages without a module folder' {
        $outputFolder = Join-Path $TestDrive 'markdown'
        $files = New-MarkdownCommandHelp -CommandInfo (Get-Command Get-Date) -OutputFolder $outputFolder -NoModuleFolder -WithModulePage

        $files.Name | Should -Contain 'Get-Date.md'
        $files.Name | Should -Contain 'Microsoft.PowerShell.Utility.md'
        foreach ($file in $files) {
            $file.DirectoryName | Should -Be $outputFolder
        }
    }

    It 'exports MAML directly to the output folder' {
        $outputFolder = Join-Path $TestDrive 'maml'
        $helpObject = Import-MarkdownCommandHelp -Path "$PSScriptRoot/assets/get-date.md"
        $file = Export-MamlCommandHelp -CommandHelp $helpObject -OutputFolder $outputFolder -NoModuleFolder

        $file.DirectoryName | Should -Be $outputFolder
        [xml]$maml = Get-Content -LiteralPath $file.FullName -Raw
        $maml.SelectSingleNode("//*[local-name()='details']/*[local-name()='name']").InnerText | Should -Be 'Get-Date'
    }

    It 'rejects a shared MAML filename for different modules' {
        $outputFolder = Join-Path $TestDrive 'maml-collision'
        $first = Import-MarkdownCommandHelp -Path "$PSScriptRoot/assets/get-date.md"
        $second = [Microsoft.PowerShell.PlatyPS.Model.CommandHelp]::new($first)
        $second.ModuleName = 'OtherModule'

        { Export-MamlCommandHelp -CommandHelp $first,$second -OutputFolder $outputFolder -NoModuleFolder -Force } |
            Should -Throw -ErrorId 'DuplicateHelpFile,Microsoft.PowerShell.PlatyPS.ExportMamlCommandHelpCommand'
        Get-ChildItem -LiteralPath $outputFolder -File | Should -BeNullOrEmpty
    }

    It 'rejects duplicate Markdown destinations even with Force' {
        $outputFolder = Join-Path $TestDrive 'collision'
        $command = Get-Command Get-Date
        { New-MarkdownCommandHelp -CommandInfo $command,$command -OutputFolder $outputFolder -NoModuleFolder -Force } |
            Should -Throw -ErrorId 'DuplicateHelpFile,Microsoft.PowerShell.PlatyPS.NewMarkdownHelpCommand'
        Get-ChildItem -LiteralPath $outputFolder -File | Should -BeNullOrEmpty
    }
}
