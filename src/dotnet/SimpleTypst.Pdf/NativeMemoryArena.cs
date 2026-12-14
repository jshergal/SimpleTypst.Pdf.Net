using System.Runtime.InteropServices;

namespace SimpleTypst.Pdf;

internal sealed unsafe class NativeMemoryArena(nuint arenaSize) : IDisposable
{
    private void* _memoryBlock = NativeMemory.Alloc(arenaSize);

    private nuint _currentLocation = 0;

    public Span<byte> AllocateArray(int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(size, 0);

        if (_currentLocation + (nuint)size >= arenaSize)
        {
            throw new OutOfMemoryException();
        }
        
        var span = new Span<byte>(((byte*)_memoryBlock + _currentLocation), size);
        _currentLocation += (nuint)size;

        return span;
    }
    
    public void Dispose()
    {
        if (_memoryBlock != null)
        {
            NativeMemory.Free(_memoryBlock);
            _memoryBlock = null;
        }
    }
}