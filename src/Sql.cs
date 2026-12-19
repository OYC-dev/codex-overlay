using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
namespace OverlayApp;

// The Windows component is used read-only. Do not open unknown files with create flags.
internal sealed class Sql:IDisposable
{
    const string Lib="winsqlite3.dll";
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,int bytes,out IntPtr stmt,IntPtr rest);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr stmt);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr stmt,int index);
    [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text(IntPtr stmt,int index,[MarshalAs(UnmanagedType.LPUTF8Str)]string value,int n,IntPtr destructor);
    IntPtr db;
    public Sql(string file)
    {
        if(sqlite3_open_v2(file,out db,1,IntPtr.Zero)!=0) {Dispose();throw new IOException("Codex DB 열기 실패");}
        sqlite3_busy_timeout(db,150);
    }
    public List<string[]> Rows(string query,params string[] values)
    {
        if(sqlite3_prepare_v2(db,query,-1,out var stmt,IntPtr.Zero)!=0) throw new IOException("Codex DB 구조 변경");
        try
        {
            for(int i=0;i<values.Length;i++)
                if(sqlite3_bind_text(stmt,i+1,values[i],-1,new IntPtr(-1))!=0) throw new IOException("DB 매개변수 오류");
            var rows=new List<string[]>();
            int result;
            while((result=sqlite3_step(stmt))==100)
            {
                var row=new string[sqlite3_column_count(stmt)];
                for(int i=0;i<row.Length;i++) row[i]=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,i))??"";
                rows.Add(row);
            }
            if(result!=101) throw new IOException("Codex DB 읽기 지연");
            return rows;
        }
        finally {sqlite3_finalize(stmt);}
    }
    public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
}
