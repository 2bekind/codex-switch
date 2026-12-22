// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import Foundation
import Darwin

enum MindStream {
    private typealias Create = @convention(c) () -> OpaquePointer?
    private typealias Single = @convention(c) (OpaquePointer) -> UInt
    private typealias Step = @convention(c) (OpaquePointer,UnsafeMutableRawPointer,UnsafeMutableRawPointer) -> UInt
    private typealias Failed = @convention(c) (UInt) -> UInt32

    static func lines(_ file:URL,_ offset:Int64,_ cancelled:()->Bool,_ consume:(Data,Int64)->Void) throws {
        let handle = try FileHandle(forReadingFrom:file)
        defer { try? handle.close() }
        var pending = Data()
        var position = offset
        var tooLong = false
        func feed(_ input:Data) {
            var start = input.startIndex
            while start<input.endIndex {
                let end = input[start...].firstIndex(of:10) ?? input.endIndex
                if pending.count+end-start>8388608 { tooLong = true }
                if !tooLong { pending.append(contentsOf:input[start..<end]) }
                position += Int64(end-start)
                if end==input.endIndex { break }
                position += 1
                if !tooLong { consume(pending,position) }
                pending.removeAll(keepingCapacity:true)
                tooLong = false
                start = end+1
            }
        }
        if file.pathExtension != "zst" {
            try handle.seek(toOffset:UInt64(offset))
            while let chunk = try handle.read(upToCount:131072),!chunk.isEmpty {
                if cancelled() { throw CancellationError() }
                feed(chunk)
            }
            return
        }
        guard let path = Bundle.main.privateFrameworksURL?.appendingPathComponent("libzstd.dylib").path,
              let lib = dlopen(path,RTLD_LOCAL|RTLD_NOW) else { throw CocoaError(.fileReadUnknown) }
        defer { dlclose(lib) }
        func symbol<T>(_ name:String,_ type:T.Type) throws -> T {
            guard let ptr = dlsym(lib,name) else { throw CocoaError(.fileReadUnknown) }
            return unsafeBitCast(ptr,to:type)
        }
        let create = try symbol("ZSTD_createDStream",Create.self)
        let release = try symbol("ZSTD_freeDStream",Single.self)
        let initialize = try symbol("ZSTD_initDStream",Single.self)
        let step = try symbol("ZSTD_decompressStream",Step.self)
        let failed = try symbol("ZSTD_isError",Failed.self)
        guard let ctx = create() else { throw CocoaError(.fileReadUnknown) }
        defer { _ = release(ctx) }
        guard failed(initialize(ctx))==0 else { throw CocoaError(.fileReadUnknown) }
        var complete = false
        let capacity = 131072
        let output = UnsafeMutableRawPointer.allocate(byteCount:capacity,alignment:16)
        defer { output.deallocate() }
        while let chunk = try handle.read(upToCount:capacity),!chunk.isEmpty {
            try chunk.withUnsafeBytes { (bytes:UnsafeRawBufferPointer) in
                var src = [UInt(bitPattern:bytes.baseAddress!),UInt(bytes.count),0]
                var drain = true
                while src[2]<src[1] || !drain {
                    if cancelled() { throw CancellationError() }
                    var dst = [UInt(bitPattern:output),UInt(capacity),0]
                    let result = dst.withUnsafeMutableBytes { d in
                        src.withUnsafeMutableBytes { s in step(ctx,d.baseAddress!,s.baseAddress!) }
                    }
                    guard failed(result)==0 else { throw CocoaError(.fileReadCorruptFile) }
                    complete = result==0
                    drain = complete || dst[2]<dst[1]
                    feed(Data(bytes:output,count:Int(dst[2])))
                }
            }
        }
        if !complete { throw CocoaError(.fileReadCorruptFile) }
    }
}
