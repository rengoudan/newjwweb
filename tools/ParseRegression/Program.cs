using System.Text;

// 用法（通常由 tools/Regression/run.ps1 调用）:
//   ParseRegression check <基准目录> <drawings 目录> <输出目录> <用例名>
//   ParseRegression check3d <基准目录> <Building3DBaseline 的输出> <用例名>...   （由 run-3d.ps1 调用）
// 返回值：0 = 全部一致，1 = 有差异，2 = 参数错误
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
if (args is ["check3d", var baseDir, var legacy, .. var cases]) return Building3DCheck.Run(baseDir, legacy, cases);
if (args is not ["check", var baseline, var drawings, var output, var name])
{
    Console.Error.WriteLine("ParseRegression check <基准目录> <drawings 目录> <输出目录> <用例名>");
    return 2;
}
return RegressionCheck.Run(baseline, drawings, output, name);
