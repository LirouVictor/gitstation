"""Compila as DLLs x64 a partir dos ZIPs oficiais em uma instalação MSYS2 UCRT64 portátil."""

import argparse
import hashlib
import os
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile


FONTES = {
    "subversion-1.15.0.zip": (
        "sha512",
        "6fa25359d94d11662ffc77844a4f355dcc94634c4d5d1d8152829a494b7c4f950f15"
        "f0687812932b4bbf163ae97e718aadcacf74a218aa0907c71d05d652475e",
    ),
    "apr-1.7.6-win32-src.zip": (
        "sha256", "ded6d19a5f76e7d133d25c1c130bb34986701590245ecccceca0f2a682015e13",
    ),
    "apr-util-1.6.6-win32-src.zip": (
        "sha256", "f39984e4ce4254d97e9672fda1367f284718396e3b608d8eeb5623c542dc973f",
    ),
}


def extrair_fontes(pasta, build):
    for nome, (algoritmo, esperado) in FONTES.items():
        arquivo = pasta / nome
        with arquivo.open("rb") as entrada:
            obtido = hashlib.file_digest(entrada, algoritmo).hexdigest()
        if obtido != esperado:
            raise ValueError(f"O hash de {arquivo} não confere")
        with zipfile.ZipFile(arquivo) as zip_fonte:
            zip_fonte.extractall(build)


def substituir(arquivo, antes, depois):
    texto = arquivo.read_text(encoding="utf-8")
    if texto.count(antes) != 1:
        raise ValueError(f"Trecho esperado não encontrado em {arquivo}")
    arquivo.write_text(texto.replace(antes, depois), encoding="utf-8", newline="\n")


def compatibilizar_mingw(build):
    # Os nomes de alvos do APR já incluem "lib", ao contrário dos do Subversion.
    (build / "apr-win-name.cmake").write_text(
        'set(CMAKE_SHARED_LIBRARY_PREFIX "")\nset(CMAKE_IMPORT_LIBRARY_PREFIX "")\n',
        encoding="utf-8",
    )
    # APR usa FD_SETSIZE 1024 e os cabeçalhos do SDK precisam da ordem abaixo no MinGW.
    (build / "mingw-win32.h").write_text(
        "#define FD_SETSIZE 1024\n#define WIN32_LEAN_AND_MEAN\n"
        "#include <winsock2.h>\n#include <ws2tcpip.h>\n#include <windows.h>\n"
        "#include <ole2.h>\n#include <iphlpapi.h>\n#include <mswsock.h>\n",
        encoding="utf-8",
    )
    apr = build / "apr-1.7.6"
    apu = build / "apr-util-1.6.6"
    for arquivo, prefixo in ((apr / "include/apr_version.h", "APR"), (apu / "include/apu_version.h", "APU")):
        texto = arquivo.read_text(encoding="utf-8")
        macro = re.search(rf"#define {prefixo}_VERSION_STRING_CSV [^\n]+(?:\n[^\n]+){{2}}", texto)
        if macro is None:
            raise ValueError(f"Macro de versão ausente em {arquivo}")
        substituir(arquivo, macro[0], macro[0].replace("##", ""))
    substituir(apr / "CMakeLists.txt", "  rpcrt4\n", "  rpcrt4\n  iphlpapi\n")

    svn = build / "subversion-1.15.0"
    # Essas funções já ficam fora da compilação original quando __MINGW32__ está definido.
    substituir(svn / "CMakeLists.txt", "    set(def_file_path", '''    if (MINGW)
      list(APPEND filter_names
        "svn_auth__get_windows_ssl_server_authority_provider"
        "svn_auth_get_windows_simple_provider"
        "svn_auth_get_windows_ssl_client_cert_pw_provider"
        "svn_auth_get_windows_ssl_server_trust_provider")
    endif()

    set(def_file_path''')
    # O mlang.h declara o IID, mas a libuuid do MinGW não o define.
    substituir(svn / "subversion/libsvn_subr/win32_xlate.c", "#include <mlang.h>", '''#include <mlang.h>

#if defined(__MINGW32__)
const IID IID_IMultiLanguage = {
  0x275c23e1, 0x3747, 0x11d0, {0x9f, 0xea, 0x00, 0xaa, 0x00, 0x3f, 0x86, 0x46}
};
#endif''')


def compilar(pasta, build):
    ucrt = pasta / "msys64/ucrt64"
    binario = ucrt / "bin"
    prefixo = build / "nativo"
    env = os.environ | {"PATH": os.pathsep.join(map(str, (binario, prefixo / "bin", os.environ["PATH"])))}
    cmake = binario / "cmake.exe"
    opcoes = (
        "-G", "Ninja", "-DCMAKE_BUILD_TYPE=Release", "-DCMAKE_POLICY_VERSION_MINIMUM=3.5",
        f'-DCMAKE_C_FLAGS=-D_WIN32_WINNT=0x0A00 -Wno-error=incompatible-pointer-types -include "{(build / "mingw-win32.h").as_posix()}"',
        "-DCMAKE_SHARED_LINKER_FLAGS=-static-libgcc",
    )

    def cmake_executar(*args):
        subprocess.run([cmake, *args], cwd=build, env=env, check=True)

    apr_opcoes = (
        f"-DCMAKE_PROJECT_INCLUDE={(build / 'apr-win-name.cmake').as_posix()}",
        f"-DCMAKE_INSTALL_PREFIX={prefixo.as_posix()}", "-DINSTALL_PDB=OFF",
    )
    cmake_executar("-S", "apr-1.7.6", "-B", "apr-build", *opcoes, *apr_opcoes,
                  "-DMIN_WINDOWS_VER=0x0A00", "-DAPR_BUILD_STATIC=OFF")
    cmake_executar("--build", "apr-build", "--parallel", "6")
    cmake_executar("--install", "apr-build")

    expat = f"-DEXPAT_LIBRARY={(ucrt / 'lib/libexpat.a').as_posix()}"
    apr_lib = (prefixo / "lib/libapr-1.dll.a").as_posix()
    cmake_executar("-S", "apr-util-1.6.6", "-B", "apu-build", *opcoes, *apr_opcoes,
                  f"-DAPR_LIBRARIES={apr_lib}", expat, "-DAPR_HAS_LDAP=OFF", "-DAPU_HAVE_ODBC=OFF")
    cmake_executar("--build", "apu-build", "--parallel", "6")
    cmake_executar("--install", "apu-build")

    cmake_executar("-S", "subversion-1.15.0", "-B", "svn-build", *opcoes,
                  f"-DCMAKE_PREFIX_PATH={prefixo.as_posix()};{ucrt.as_posix()}",
                  f"-DAPR_LIBRARY_SHARED={apr_lib}",
                  f"-DAPRUTIL_LIBRARY_SHARED={(prefixo / 'lib/libaprutil-1.dll.a').as_posix()}",
                  expat, f"-DSQLite3_LIBRARY={(ucrt / 'lib/libsqlite3.a').as_posix()}",
                  "-DZLIB_USE_STATIC_LIBS=ON", "-DSVN_ENABLE_PROGRAMS=OFF", "-DSVN_ENABLE_RA_SERF=OFF",
                  "-DSVN_ENABLE_RA_LOCAL=OFF", "-DSVN_ENABLE_RA_SVN=OFF", "-DSVN_ENABLE_FS_FS=OFF",
                  "-DSVN_ENABLE_FS_X=OFF", "-DSVN_USE_WIN32_CRASHHANDLER=OFF", "-DSVN_USE_PKG_CONFIG=OFF")
    cmake_executar("--build", "svn-build", "--target", "libsvn_diff", "--parallel", "6")
    destino = build / "dlls"
    destino.mkdir()
    for arquivo in ("nativo/bin/libapr-1.dll", "nativo/bin/libaprutil-1.dll",
                    "svn-build/libsvn_subr-1.dll", "svn-build/libsvn_diff-1.dll"):
        origem = build / arquivo
        subprocess.run([binario / "strip.exe", "--strip-unneeded", "-o", destino / origem.name, origem],
                       env=env, check=True)
    print(f"DLLs geradas em {destino}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pasta", type=Path, help="Pasta dos ZIPs originais e do diretório msys64")
    pasta = parser.parse_args().pasta.resolve(strict=True)
    build = Path(tempfile.mkdtemp(prefix="apache-build-", dir=pasta))
    extrair_fontes(pasta, build)
    compatibilizar_mingw(build)
    compilar(pasta, build)
