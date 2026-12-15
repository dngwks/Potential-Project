param(
    [Parameter(Mandatory)][string]$PluginPath,
    [Parameter(Mandatory)][string]$CorePath
)
$ErrorActionPreference = 'Stop'

# Inspect assembly metadata only. Do not load or invoke the Unity component.
Add-Type -Path (Join-Path $CorePath 'Mono.Cecil.dll')
$attribute = 'Il2CppInterop.Runtime.Attributes.HideFromIl2CppAttribute'
$runtime = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $CorePath 'Il2CppInterop.Runtime.dll'))
try {
    $injector = $runtime.MainModule.GetType('Il2CppInterop.Runtime.Injection.ClassInjector')
    $eligibility = $injector.Methods | Where-Object Name -eq 'IsMethodEligible'
    $predicates = @($eligibility.Body.Instructions |
        Where-Object { $_.OpCode.Name -eq 'ldftn' -and $_.Operand -is [Mono.Cecil.MethodDefinition] } |
        ForEach-Object Operand)
    $attributeCheck = @($predicates | Where-Object {
        @($_.Body.Instructions | Where-Object {
            $_.OpCode.Name -eq 'ldtoken' -and $_.Operand.FullName -eq $attribute
        }).Count -gt 0
    })
    if ($attributeCheck.Count -eq 0) {
        throw 'Installed method eligibility no longer references the expected hide attribute.'
    }
} finally {
    $runtime.Dispose()
}

$plugin = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($PluginPath)
try {
    $bridge = $plugin.MainModule.GetType('PotentialProject.G1.ProbeBehaviour')
    $controller = $plugin.MainModule.GetType('PotentialProject.G1.ProbeController')
    $attach = @($bridge.Methods | Where-Object Name -eq 'Attach')
    if ($bridge.BaseType.FullName -ne 'UnityEngine.MonoBehaviour' -or
        $controller.BaseType.FullName -ne 'System.Object' -or
        $attach.Count -ne 1 -or
        $attach[0].Parameters.Count -ne 1 -or
        $attach[0].Parameters[0].ParameterType.FullName -ne $controller.FullName -or
        $attribute -notin $attach[0].CustomAttributes.AttributeType.FullName) {
        throw 'The Unity component must attach its CLR controller through a hidden method.'
    }

    $exposed = @($bridge.Methods | Where-Object {
        !$_.IsConstructor -and !$_.IsStatic -and $attribute -notin $_.CustomAttributes.AttributeType.FullName
    })
    if (($exposed.Name | Sort-Object) -join ',' -ne 'OnDestroy,Update' -or
        @($exposed | Where-Object {
            ! $_.IsPublic -or $_.Parameters.Count -ne 0 -or $_.ReturnType.FullName -ne 'System.Void'
        }).Count -ne 0) {
        throw 'The Unity component exposes an unexpected registration method or signature.'
    }
    if (@($bridge.Fields).Count -ne 1 -or $bridge.Fields[0].FieldType.FullName -ne $controller.FullName) {
        throw 'The Unity component must hold exactly one plain CLR controller reference.'
    }
    $probe = $plugin.MainModule.GetType('PotentialProject.G1.MatchIdentityProbe')
    $hook = $plugin.MainModule.GetType('PotentialProject.G1.MatchUiCapture')
    if ($null -eq $probe -or $null -eq $hook) { throw 'Compiled match path missing.' }
    $methods = @($controller.Methods) + @($probe.Methods) + @($hook.Methods) +
        @($probe.NestedTypes | ForEach-Object Methods)
    $blockedCalls = @($methods | Where-Object HasBody | ForEach-Object { $_.Body.Instructions } | Where-Object {
        $_.Operand -is [Mono.Cecil.MemberReference] -and
        $_.Operand.DeclaringType.FullName -match 'SeasonCareerStatsReader|PlayerProbe|FmSource|ScalarControls|P1Probe|PlayerReferenceSource'
    })
    if ($blockedCalls.Count -ne 0 -or $plugin.MainModule.GetType('PotentialProject.G1.P1Probe')) {
        throw 'Match identity path references a blocked runner.'
    }
    $postfix = @($hook.Methods | Where-Object Name -match '^After(Initialised|Shutdown)$')
    if ($postfix.Count -ne 2 -or @($postfix | Where-Object {
        !$_.IsStatic -or $_.ReturnType.FullName -ne 'System.Void' -or
        @($_.Body.Instructions | Where-Object { $_.OpCode.Name -match '^stind|^starg' }).Count -ne 0
    }).Count -ne 0) { throw 'Match postfix signature or by-ref write check failed.' }
    $initialised = $postfix | Where-Object Name -eq 'AfterInitialised'
    $shutdown = $postfix | Where-Object Name -eq 'AfterShutdown'
    if (($initialised.Parameters.ParameterType.FullName -join ',') -ne
        'FM.Match.FMMatchUIComponent,FM.Match.MatchSetup&' -or
        ($shutdown.Parameters.ParameterType.FullName -join ',') -ne 'FM.Match.FMMatchUIComponent') {
        throw 'Match postfix no longer matches installed method arguments.'
    }
    Write-Host 'PASS MatchIdentity call isolation and read-only postfix argument boundary'
    Write-Host 'PASS installed hide attribute and compiled Unity/CLR registration boundary'
} finally {
    $plugin.Dispose()
}
