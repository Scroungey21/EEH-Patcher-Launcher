$p = Start-Process -FilePath '.\epic.exe' -ArgumentList '-batchmode','-nographics' -PassThru
Start-Sleep 35
Stop-Process -Id $p.Id -Force
Write-Output ('killed ' + $p.Id)
