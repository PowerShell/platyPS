# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

Describe "Export-MamlCommandHelp tests" {
    BeforeAll {
        $assetDir = Join-Path $PSScriptRoot "assets"
        $markdownFiles = 'get-date.md', 'Import-Module.md', 'Invoke-Command.md', 'Out-Null.md'
        $chObjects = $markdownFiles | Foreach-Object { Import-MarkdownCommandHelp  (Join-Path $assetDir $_) }
        $outputDirectory = Join-Path $TESTDRIVE MamlBase
        $f1 = "$outputDirectory/Microsoft.PowerShell.Core/System.Management.Automation.dll-Help.xml"
        $f2 = "$outputDirectory/Microsoft.PowerShell.Utility/Microsoft.PowerShell.Commands.Utility.dll-Help.xml"
    }

    Context "Basic Operations" {

        # needed by subesequent tests
        It "Should create a file" {
            $chObjects | Export-MamlCommandHelp -OutputFolder $outputDirectory
            $outputDirectory | Should -Exist
            $f1 | Should -Exist
            $f2 | Should -Exist
        }

        # this test relies on the previous test to create the file
        It "Should have the proper default encoding" {
            $bytes = [io.file]::ReadAllBytes($f1)[0,1]
            $bytes | Should -Be 60, 63
            $bytes = [io.file]::ReadAllBytes($f2)[0,1]
            $bytes | Should -Be 60, 63
        }

        It "Should have a warning if the file already exists" {
            $chObjects | Export-MamlCommandHelp -OutputFolder $outputDirectory -WarningVariable warnvar
            $warnvar.Count | Should -Be 2
        }

        It "Should not have an error if the file already exists and -Force is used" {
            Start-Sleep -Seconds 5
            $chObjects | Export-MamlCommandHelp -OutputFolder $outputDirectory -Force
            $fi = Get-ChildItem $f1
            $fi.LastWriteTime | Should -BeGreaterThan (Get-Date).AddSeconds(-5)
        }

        It "Should create the file with the proper encoding" {
            Remove-Item -Path $outputDirectory -ErrorAction SilentlyContinue -Recurse
            $chObjects | Export-MamlCommandHelp -OutputFolder $outputDirectory -Encoding ([System.Text.Encoding]::Unicode)
            $bytes = [io.file]::ReadAllBytes($f1)[0,1]
            $bytes | Should -Be 255, 254
            $bytes = [io.file]::ReadAllBytes($f2)[0,1]
            #$bytes = Get-Content -Path $f1 -AsByteStream | Select-Object -First 2
            $bytes | Should -Be 255, 254
        }

        It "Using WhatIf should not result in a file" {
            Remove-Item -Path $outputDirectory -Recurse
            $chObjects | Export-MamlCommandHelp -OutputFolder $outputDirectory -WhatIf
            $outputDirectory | Should -Not -Exist
        }
    }

    Context "Content Tests" {
        BeforeAll {
            $chObjects | Export-MamlCommandHelp -OutputFolder $outputDirectory -Force
            $xml = [xml](Get-Content -Path $f1)
            $namespace = $xml.helpItems.NamespaceURI
            $ns = [System.Xml.XmlNamespaceManager]::new($xml.NameTable)
            $ns.AddNamespace('maml', $xml.helpItems.maml)
            $ns.AddNamespace('command', $xml.helpItems.command[0]) # this is because we have both an attribute and a node with the same name
            $ns.AddNamespace('dev', $xml.helpItems.dev)
            $xml2 = [xml](Get-Content -Path $f2)
            $namespace = $xml2.helpItems.NamespaceURI
            $ns2 = [System.Xml.XmlNamespaceManager]::new($xml2.NameTable)
            $ns2.AddNamespace('maml', $xml2.helpItems.maml)
            $ns2.AddNamespace('command', $xml2.helpItems.command[0]) # this is because we have both an attribute and a node with the same name
            $ns2.AddNamespace('dev', $xml2.helpItems.dev)
        }

        It "Should have the proper number of commands" {
            $xml.SelectNodes('//command:command', $ns).Count | Should -Be 3
        }

        It "Should have the proper list of commands" {
            $xml.SelectNodes('//command:command/command:details/command:name', $ns)."#text" | Should -Be 'Import-Module', 'Invoke-Command', 'Out-Null'
        }

        It "Should have the proper number of parameters for Get-Date" {
            $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).Parameters.parameter.Count | Should -Be 13
        }

        It "Should have the proper number of parameters for Import-Module" {
            $xml.SelectNodes('//command:command', $ns).Where({$_.details.name -eq "Import-Module"}).Parameters.parameter.Count | Should -Be 26
        }

        It "Should have the proper number of parameters for Invoke-Command" {
            $xml.SelectNodes('//command:command', $ns).Where({$_.details.name -eq "Invoke-Command"}).Parameters.parameter.Count | Should -Be 37
        }

        It "Should have the proper number of parameters for Out-Null" -skip:($PSVersionTable.PSVersion.Major -eq 5) {
            $xml.SelectNodes('//command:command', $ns).Where({$_.details.name -eq "Out-Null"}).Parameters.parameter.Count | Should -Be 1
        }

        It "Should have the proper number of examples" {
            $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).examples.example.Count | Should -Be 10
        }

        It "Should have the proper number of inputs" -skip:($PSVersionTable.PSVersion.Major -eq 5) {
            $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).inputTypes.inputType.Count | Should -Be 1
        }

        It "Should have the proper number of outputs" {
            $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).returnValues.returnValue.Count | Should -Be 2
        }

        It "Should have the proper number of relatedLinks" {
            $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).relatedLinks.navigationLink.Count | Should -Be 7
        }

        It "Should have the same content for the description" {
            # reconstruct the description from the objects, also remove white space as maml can add/remove
            $expected = $chObjects.Where({$_.title -eq "Get-Date"}).Description
            $observed = $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).description.para
            $expectedStr = ($expected -join "") -replace "[`n`r ]"
            $observedStr = ($observed -join "") -replace "[`n`r ]"
            $observedStr | Should -Be $expectedStr
        }

        It "Should have proper titles for examples" {
            $expected = $chObjects.Where({$_.title -eq "Get-Date"}).Examples.Title.Foreach({"--------- ${_} ---------"})
            $observed = $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).examples.example.title
            $observed | Should -Be $expected
        }

        It "Should have the line break workaround in the example code" {
            $m = Import-MarkdownCommandHelp -Path (Join-Path $assetDir 'get-date.md')
            $mamlFie = $m | Export-MamlCommandHelp -OutputFolder $outputDirectory -Force
            $mamlFie | Should -FileContentMatch '<maml:para>&#x80;</maml:para>'
        }

        It "Should have online help uri" {
            $m = Import-MarkdownCommandHelp -Path (Join-Path $assetDir 'Get-Date.V2.md')
            $mamlFile = $m | Export-MamlCommandHelp -OutputFolder "$outputDirectory/helpuri" -Force
            $mamlFile | Should -Exist
            $maml = Get-Content -Path $mamlFile -Raw
            $maml | Should -BeLike '*<maml:uri>https://learn.microsoft.com/powershell/module/microsoft.powershell.utility/get-date?view=powershell-7.4&amp;WT.mc_id=ps-gethelp</maml:uri>*'
        }

        It "Preserves documented default parameter values in MAML" {
            $command = Import-MarkdownCommandHelp -Path (Join-Path $assetDir 'Get-Date.V2.md')
            $command.Examples.Clear()
            $command.Parameters.Where({ $_.Name -eq 'Date' })[0].DefaultValue = 'today & tomorrow'
            $command.Parameters.Where({ $_.Name -eq 'DisplayHint' })[0].DefaultValue = ''
            $mamlFile = $command | Export-MamlCommandHelp -OutputFolder "$outputDirectory/default-values" -Force

            $document = [xml](Get-Content -LiteralPath $mamlFile -Raw)
            $ns = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
            foreach ($prefix in 'maml', 'command', 'dev') {
                $ns.AddNamespace($prefix, $document.DocumentElement.GetNamespaceOfPrefix($prefix))
            }

            $parameters = '//command:parameters/command:parameter'
            $document.SelectSingleNode("${parameters}[maml:name='Date']/dev:defaultValue", $ns).InnerText |
                Should -BeExactly 'today & tomorrow'
            $document.SelectSingleNode("${parameters}[maml:name='DisplayHint']/dev:defaultValue", $ns) |
                Should -BeNullOrEmpty

            $imported = Import-MamlHelp -Path $mamlFile
            $imported.Parameters.Where({ $_.Name -eq 'Date' }).DefaultValue | Should -BeExactly 'today & tomorrow'
        }

        It "Should have the proper aliases for Get-Date" {
            $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).Parameters.parameter.
                  Where({$_.Name -in @('Date', 'UnixTimeSeconds')}).aliases | Should -Be 'LastWriteTime', 'UnixTime'
        }

        It "Should have the proper parameterValueGroup for 'DisplayHint' parameter of Get-Date" {
            $parameter = $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"}).
                               parameters.parameter.Where({$_.Name -eq 'DisplayHint'})
            $parameter.SelectNodes('./command:parameterValueGroup/command:parameterValue', $ns2).'#text' |
                Should -BeExactly 'Date', 'Time', 'DateTime'
        }

        It "Should have the proper values for '<name>' syntax parameter of Get-Date" -testcases @(
            @{ name = "Date";  position = "0";     aliases = "LastWriteTime"; parameterValue = "DateTime"; type = "System.DateTime"; },
            @{ name = "Year";  position = "named"; aliases = "none";          parameterValue = "Int32";    type = "System.Int32"; },
            @{ name = "AsUTC"; position = "named"; aliases = "none";          parameterValue = $null;      type = "System.Management.Automation.SwitchParameter" }
        ) {
            param($name, $position, $aliases, $parameterValue, $type)

            $command = $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"})
            $syntaxParam = $command.syntax.syntaxItem[0].parameter.Where({$_.name -eq $name});
            $syntaxParam.Count | Should -Be 1;
            $syntaxParam.position | Should -BeExactly $position
            $syntaxParam.aliases | Should -BeExactly $aliases
            if ($null -eq $parameterValue)
            {
                $syntaxParam.parameterValue | Should -BeNullOrEmpty
            }
            else
            {
                $syntaxParam.parameterValue."#text" | Should -BeExactly $parameterValue
                $syntaxParam.parameterValue.required | Should -BeExactly 'true'
            }
            $syntaxParam.type.name | Should -BeExactly $type
        }

        It "Should have the proper values for '<name>' parameter of Get-Date" -testcases @(
            @{ name = "Date";  position = "0";     aliases = "LastWriteTime"; parameterValue = "System.DateTime"; type = "System.DateTime"; },
            @{ name = "Year";  position = "Named"; aliases = "none";          parameterValue = "System.Int32";    type = "System.Int32"; },
            @{ name = "AsUTC"; position = "Named"; aliases = "none";          parameterValue = $null;             type = "System.Management.Automation.SwitchParameter" }
        ) {
            param($name, $position, $aliases, $parameterValue, $type)

            $command = $xml2.SelectNodes('//command:command', $ns2).Where({$_.details.name -eq "Get-Date"})
            $param = $command.parameters.parameter.Where({$_.name -eq $name});
            $param.Count | Should -Be 1;
            $param.position | Should -BeExactly $position
            $param.aliases | Should -BeExactly $aliases
            if ($null -eq $parameterValue)
            {
                $param.parameterValue | Should -BeNullOrEmpty
            }
            else
            {
                $param.parameterValue."#text" | Should -BeExactly $parameterValue
                $param.parameterValue.required | Should -BeExactly 'true'
            }
            $param.type.name | Should -BeExactly $type
        }
    }
}
