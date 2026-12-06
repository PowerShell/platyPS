# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe 'New-MarkdownModuleFile' {
    It 'writes explicit locale, help URI and custom module metadata' {
        $helpObject = New-CommandHelp -CommandInfo (Get-Command Get-Date)
        $output = New-MarkdownModuleFile -CommandHelp $helpObject -OutputFolder $TestDrive -Locale 'fr-FR' `
            -HelpInfoUri 'https://example.org/help' -Metadata @{ 'Generated On' = 'test build' }

        $result = Import-MarkdownModuleFile -Path $output.FullName
        $result.Metadata['Locale'] | Should -Be 'fr-FR'
        $result.Metadata['HelpInfoUri'] | Should -Be 'https://example.org/help'
        $result.Metadata['Generated On'] | Should -Be 'test build'
    }
}
