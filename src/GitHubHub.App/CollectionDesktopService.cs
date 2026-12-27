using System.IO;
using System.Text;
using System.Windows;
using GitHubHub.Application.Collections;
using Microsoft.Win32;
namespace GitHubHub.App;
public sealed class CollectionDesktopService:ICollectionDesktop
{
    public Task<bool> ConfirmDeleteAsync(string name)=>Task.FromResult(MessageBox.Show($"确认删除 {name}？此操作只删除登记，不删除本地项目文件。","确认删除",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes);
    public async Task<string?> ReadImportAsync(CancellationToken token)
    {
        var dialog=new OpenFileDialog{Filter="合集 JSON (*.json)|*.json",CheckFileExists=true};
        if(dialog.ShowDialog()!=true)return null;
        await using var file=new FileStream(dialog.FileName,FileMode.Open,FileAccess.Read,FileShare.Read,4096,true);
        if(file.Length>CollectionManager.MaxBytes)throw new ArgumentException("导入文件超过 1 MiB。");
        var bytes=new byte[CollectionManager.MaxBytes+1];var count=0;
        while(count<bytes.Length){var n=await file.ReadAsync(bytes.AsMemory(count),token);if(n==0)break;count+=n;}
        if(count>CollectionManager.MaxBytes)throw new ArgumentException("导入文件超过 1 MiB。");
        var text=new UTF8Encoding(false,true).GetString(bytes,0,count);
        return text.TrimStart('﻿');
    }
    public async Task<bool> WriteExportAsync(string json,CancellationToken token)
    {
        var dialog=new SaveFileDialog{Filter="合集 JSON (*.json)|*.json",FileName="collection.json",AddExtension=true,OverwritePrompt=true};
        if(dialog.ShowDialog()!=true)return false;
        var temporary=dialog.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{await File.WriteAllTextAsync(temporary,json,new UTF8Encoding(false),token);token.ThrowIfCancellationRequested();File.Move(temporary,dialog.FileName,true);return true;}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
