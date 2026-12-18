# Apache Subversion no resolvedor de conflitos

As DLLs Windows x64 são compiladas pelo GitStation a partir dos fontes oficiais do [Apache Subversion 1.15.0](https://subversion.apache.org/download.cgi), do [APR 1.7.6 e APR-util 1.6.6](https://apr.apache.org/download.cgi), sem Authenticode. Os SHA-512 e SHA-256 dos arquivos-fonte ficam fixados em `compilar.py`. Também foram conferidas as assinaturas PGP dos três ZIPs com as chaves publicadas pela Apache.

A publicação inclui `libsvn_diff-1.dll`, `libsvn_subr-1.dll`, `libapr-1.dll` e `libaprutil-1.dll` ao lado do executável. Expat, zlib e SQLite são vinculados estaticamente. Os demais imports são DLLs do Windows. As licenças e os avisos acompanham a publicação.

## Recompilar

1. Na mesma pasta, coloque `subversion-1.15.0.zip`, `apr-1.7.6-win32-src.zip`, `apr-util-1.6.6-win32-src.zip` e um diretório `msys64` com o ambiente [UCRT64](https://www.msys2.org/docs/environments/#ucrt64).
2. No UCRT64, instale os pacotes `mingw-w64-ucrt-x86_64-gcc`, `mingw-w64-ucrt-x86_64-cmake`, `mingw-w64-ucrt-x86_64-ninja`, `mingw-w64-ucrt-x86_64-expat`, `mingw-w64-ucrt-x86_64-zlib` e `mingw-w64-ucrt-x86_64-sqlite3`. O build atual usou GCC 16.2.0, CMake 4.5.1, Ninja 1.13.2, Expat 2.11.0, zlib 1.4 e SQLite 3.55.0.
3. Execute `python compilar.py <pasta>` no Windows. O script confere os hashes, extrai os fontes para uma pasta descartável e aplica os ajustes de compatibilidade com MinGW. As DLLs finais ficam na subpasta `dlls` indicada no fim do build.

## Binários incluídos nesta versão

| Arquivo | SHA-256 |
| --- | --- |
| `libapr-1.dll` | `53A49CDF08338F5A7EA8BB2799E9ECD2CB68AE3DB11797592E6586500CE0D489` |
| `libaprutil-1.dll` | `DF92F4732BD3E9FB958569AE7878E4CF4F14323B06618085EAB9EDF80B0EDEDF` |
| `libsvn_diff-1.dll` | `EE7B5A5512BAE9EFEBE256BCEF14D96004C3F534611C681AD8A04348D1F48FFC` |
| `libsvn_subr-1.dll` | `B263967A96B6F94AD46C47508AA7EDB93983E3291BFAF07AD87C25B429A6B650` |

Ao atualizar, confira os imports das DLLs, atualize as licenças e compare os blocos pendentes e o texto resolvido com o TortoiseGitMerge usando as mesmas opções de comparação.
