param([string] $AssemblyPath)

# Tests use only fabricated CSV files. Never open the user's accounts.csv.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$sandbox = Join-Path $project ('debug/accounts-test/' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox | Out-Null
$csv = Join-Path $sandbox '虚构账号 [test].csv'
if (-not $AssemblyPath) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $AssemblyPath = Join-Path $sandbox 'accounts-test.dll'
    $compilerArgs = @('/nologo', '/target:library', '/langversion:5', '/codepage:65001', ('/out:' + $AssemblyPath), (Join-Path $PSScriptRoot 'bjx-accounts.cs'))
    & $compiler @compilerArgs
    if ($LASTEXITCODE -ne 0) { throw '账号模块未通过 .NET Framework C# 5 编译。' }
}
$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $AssemblyPath).Path)
$reader = $assembly.GetType('BjxAccounts', $true).GetMethod('ReadRow', [Reflection.BindingFlags]'Static,NonPublic')
$header = '"账号","密码","区服","角色名称","备注"'
$script:checks = 0

function Write-TestCsv([string] $Content, [bool] $Bom = $true) {
    [IO.File]::WriteAllText($csv, $Content, [Text.UTF8Encoding]::new($Bom, $true))
}
function Read-TestRow([int] $Row = 1) {
    $reader.Invoke($null, @([string] $csv, [int] $Row))
}
function Field($Account, [string] $Name) {
    $Account.GetType().GetProperty($Name, [Reflection.BindingFlags]'Instance,NonPublic').GetValue($Account)
}
function Assert-True([bool] $Condition, [string] $Label) {
    if (-not $Condition) { throw "FAIL: $Label" }
    $script:checks++
}
function Assert-Rejected([string] $Content, [string] $Label, [int] $Row = 1) {
    Write-TestCsv $Content
    $caught = $null
    try { $null = Read-TestRow $Row } catch { $caught = $_.Exception }
    Assert-True ($null -ne $caught) $Label
    if ($caught.ToString() -match 'SENSITIVE_ACCOUNT|SENSITIVE_PASSWORD') {
        throw "FAIL: $Label 的错误输出包含单元格原文。"
    }
}

Write-TestCsv ($header + "`r`n" + '"000123","  P,a""ss!%$`\  "," 测试一区 "," 测试角色 ","备注"' + "`r`n")
$first = Read-TestRow
Assert-True ((Field $first Account) -ceq '000123') '账号保留前导零'
Assert-True ((Field $first Password) -ceq '  P,a"ss!%$`\  ') '密码的引号、逗号、空格和符号原样保留'
Assert-True ((Field $first Server) -ceq '测试一区' -and (Field $first Character) -ceq '测试角色') '只去除区服和角色首尾空格'
Assert-True ((Field $first Row) -eq 1 -and $first.ToString() -notmatch '000123|P,a') '返回行号且 ToString 不泄露凭据'
Assert-True (-not (Field $first AmbiguousCharacter)) '唯一角色可按本人头像核实'
Write-TestCsv ("账号,密码,区服,角色名称`n甲,口令,一区,同名`n甲,口令,二区,同名`n乙,口令,三区,乙角`n丙,口令,三区,乙角")
Assert-True ((Field (Read-TestRow 1) AmbiguousCharacter) -and (Field (Read-TestRow 3) AmbiguousCharacter)) '跨服或跨账号同名必须认证'

Write-TestCsv ('角色名称,区服,密码,账号' + "`n" + '角色乙,二区,口令🙂,00002') $false
$withoutBom = Read-TestRow
Assert-True ((Field $withoutBom Account) -ceq '00002' -and (Field $withoutBom Password) -ceq '口令🙂') 'UTF-8 无 BOM、中文口令、重排表头和可选备注'

# Excel's Unicode and Chinese legacy CSV encodings must preserve every value.
$encodedContent = $header + "`r`n" + '"00042","  口令,€""  ","一区","角色丁","备注"'
$gbk = [Text.Encoding]::GetEncoding(936, [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)
[IO.File]::WriteAllBytes($csv, $gbk.GetBytes($encodedContent))
$legacy = Read-TestRow
Assert-True ((Field $legacy Account) -ceq '00042' -and (Field $legacy Password) -ceq '  口令,€"  ') '无 BOM GBK，含欧元字符和密码首尾空格，必须严格保留'

$gb18030 = [Text.Encoding]::GetEncoding(54936, [Text.EncoderFallback]::ExceptionFallback, [Text.DecoderFallback]::ExceptionFallback)
[IO.File]::WriteAllBytes($csv, $gb18030.GetBytes($encodedContent.Replace('口令', '口令🙂')))
$extended = Read-TestRow
Assert-True ((Field $extended Password) -ceq '  口令🙂,€"  ') '无 BOM GB18030 四字节 Unicode 字符准确解码'

[IO.File]::WriteAllText($csv, $encodedContent.Replace('口令', '口令🙂'), [Text.UnicodeEncoding]::new($false, $true, $true))
$unicode = Read-TestRow
Assert-True ((Field $unicode Account) -ceq '00042' -and (Field $unicode Password) -ceq '  口令🙂,€"  ') '带 BOM UTF-16LE 的账号、中文与代理对原样读取'

[IO.File]::WriteAllBytes($csv, [byte[]](@(0xef, 0xbb, 0xbf) + $gbk.GetBytes($encodedContent)))
$encodingRejected = $false
try { $null = Read-TestRow } catch { $encodingRejected = $_.Exception.ToString().Contains('BOM') }
Assert-True $encodingRejected '明确 UTF-8 BOM 的文件不得偷偷按 GBK 解码'

$legacyPrefix = $gbk.GetBytes($header + "`r`n" + 'SENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色,')
[IO.File]::WriteAllBytes($csv, [byte[]]($legacyPrefix + @(0x81)))
$encodingRejected = $false
try { $null = Read-TestRow } catch { $encodingRejected = $_.Exception.ToString().Contains('编码无效') }
Assert-True $encodingRejected '合法 GBK 表头后截断的双字节字符必须拒绝，不能用替换字符容错'

$multiline = $header + "`n" + '"重复账号","口令","一区","角色甲","第一行' + "`r`n" + '第二行"' + "`n" +
    '"重复账号","另一口令","一区","角色乙",""'
Write-TestCsv $multiline
$second = Read-TestRow 2
Assert-True ((Field $second Character) -ceq '角色乙' -and (Field $second Row) -eq 2) '带换行的备注仍只占一条记录，同账号多角色合法'

Write-TestCsv ($header + "`n`n" + 'SENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色丙,')
Assert-True ((Field (Read-TestRow 2) Character) -ceq '角色丙') '空白记录保留行号但不影响后面的有效记录'
Assert-Rejected ($header + "`n`n" + 'SENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色丙,') '选择空行失败' 1
Assert-Rejected ($header + "`n,,,,`n") '选择全空单元格行失败'
Assert-Rejected $header '仅有表头不能登录'
Assert-Rejected '' '空文件不能登录'
Assert-Rejected ($header + "`n账号,密码,一区,角色,") '行号零非法' 0
Assert-Rejected ($header + "`n账号,密码,一区,角色,") '负行号非法' -1
Assert-Rejected ($header + "`n账号,密码,一区,角色,") '行号越界非法' 2
Assert-Rejected ($header + "`n账号,密码,一区,角色,") '行号超过上限非法' 10001
Assert-Rejected ('账号,密码,区服' + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区") '缺少必要列'
Assert-Rejected ('账号,密码,区服,角色名称,账号' + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色,重复") '拒绝重复列'
Assert-Rejected ('账号,密码,区服,角色名' + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色") '拒绝近似但错误的列名'
Assert-Rejected ('账号,密码,区服,角色名称,附加' + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色,数据") '拒绝未知附加列'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色") '拒绝资料列数不足'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色,备注,多余") '拒绝资料列数超出'
Assert-Rejected ($header + "`n" + '"SENSITIVE_ACCOUNT","SENSITIVE_PASSWORD,一区,角色,备注') '拒绝未闭合引号'
Assert-Rejected ($header + "`n" + 'SENSITIVE_"ACCOUNT,SENSITIVE_PASSWORD,一区,角色,备注') '拒绝裸字段中间引号'
Assert-Rejected ($header + "`n" + '"SENSITIVE_ACCOUNT"尾巴,SENSITIVE_PASSWORD,一区,角色,备注') '拒绝结束引号后的非分隔符'
Assert-Rejected ($header + "`n" + 'SENSITIVE_ACCOUNT,"SENSITIVE_PASSWORD' + "`n" + '另行",一区,角色,备注') '密码不能包含换行'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色`0,备注") '输入字段不能含 NUL'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色`t,备注") '输入字段不能含制表符'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色$([char]0x200b),备注") '输入字段不能含不可见格式字符'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色$([char]0x2028),备注") '输入字段不能含 Unicode 行分隔符'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,,一区,角色,备注") '密码不能为空'
Assert-Rejected ($header + "`n,SENSITIVE_PASSWORD,一区,角色,备注") '账号不能为空'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD, ,角色,备注") '区服不能为空'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区, ,备注") '角色不能为空'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT," + ('x' * 257) + ',一区,角色,备注') '口令长度限制'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区," + ('角' * 129) + ',备注') '角色长度限制'
Assert-Rejected ($header + "`nSENSITIVE_ACCOUNT,SENSITIVE_PASSWORD,一区,角色," + ('n' * 4097)) '单元格长度限制'

[IO.File]::WriteAllBytes($csv, [byte[]]@(0xff, 0xfe, 0x41, 0x00, 0xd8))
$encodingRejected = $false
try { $null = Read-TestRow } catch { $encodingRejected = $_.Exception.ToString().Contains('UTF-16LE') }
Assert-True $encodingRejected '拒绝不完整的 UTF-16LE，避免错误解码凭据'
[IO.File]::WriteAllBytes($csv, [byte[]]@(0xc3, 0x28))
$encodingRejected = $false
try { $null = Read-TestRow } catch { $encodingRejected = $_.Exception.ToString().Contains('UTF-8') }
Assert-True $encodingRejected '拒绝非法 UTF-8 字节'

[IO.File]::WriteAllBytes($csv, [byte[]]::new(1048577))
$oversizedRejected = $false
try { $null = Read-TestRow } catch { $oversizedRejected = $_.Exception.ToString().Contains('1 MB') }
Assert-True $oversizedRejected '文件大小限制在读取前生效'
$missingRejected = $false
try { $null = $reader.Invoke($null, @([string] (Join-Path $sandbox 'SENSITIVE_ACCOUNT-missing.csv'), [int] 1)) } catch {
    $missingRejected = -not $_.Exception.ToString().Contains('SENSITIVE_ACCOUNT')
}
Assert-True $missingRejected '文件读取异常不泄露路径或用户资料'

Write-Output "PASS: $script:checks 个账号表检查；.NET Framework C# 5 编译通过，未读取真实账号表。"
