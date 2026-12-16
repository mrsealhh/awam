// Small ABI boundary: leave Darwin's versioned structs, Mach allocations and Cocoa objects here.
#import <AppKit/AppKit.h>
#import <libproc.h>
#import <mach/mach.h>
#import <net/if.h>
#import <net/route.h>
#import <sys/sysctl.h>
#import <sys/resource.h>

struct aw_process {
    int pid, parent, threads, descriptors, application, system;
    uint64_t started, cpu_ns, resident, footprint, read, written;
    char name[128];
};

int aw_path(int pid, char *buf, int length) {
    return proc_pidpath(pid, buf, length);
}

int aw_processes(struct aw_process *rows, int capacity) {
    int *pids = calloc(capacity, sizeof(int));
    if (!pids) return -1;
    int count = proc_listallpids(pids, capacity * sizeof(int));
    if (count >= capacity || count <= 0) { free(pids); return count; }
    int used = 0;
    for (int i = 0; i < count; ++i) {
        int pid = pids[i];
        if (pid <= 0) continue;
        struct proc_taskallinfo task = {0};
        if (proc_pidinfo(pid, PROC_PIDTASKALLINFO, 0, &task, sizeof(task)) != sizeof(task)) {
            if (proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &task.pbsd, sizeof(task.pbsd)) != sizeof(task.pbsd)) continue;
        }
        struct proc_bsdinfo *bsd = &task.pbsd;
        struct aw_process *row = &rows[used++];
        *row = (struct aw_process){
            .pid = pid, .parent = bsd->pbi_ppid, .threads = task.ptinfo.pti_threadnum,
            .descriptors = bsd->pbi_nfiles, .system = bsd->pbi_uid == 0,
            .started = bsd->pbi_start_tvsec * 1000000ULL + bsd->pbi_start_tvusec,
            .resident = task.ptinfo.pti_resident_size,
            .cpu_ns = task.ptinfo.pti_total_user + task.ptinfo.pti_total_system,
        };
        struct rusage_info_v2 usage = {0};
        if (proc_pid_rusage(pid, RUSAGE_INFO_V2, (rusage_info_t *)&usage) == 0) {
            row->footprint = usage.ri_phys_footprint;
            row->read = usage.ri_diskio_bytesread;
            row->written = usage.ri_diskio_byteswritten;
        }
        char path[PROC_PIDPATHINFO_MAXSIZE];
        const char *name = bsd->pbi_name[0] ? bsd->pbi_name : bsd->pbi_comm;
        if (proc_pidpath(pid, path, sizeof(path)) > 0) {
            char *file = strrchr(path, '/');
            if (file && file[1]) name = file + 1;
            char *app = strstr(path, ".app/Contents/MacOS/");
            row->application = app && app + strlen(".app/Contents/MacOS") == file;
        }
        strlcpy(row->name, name, sizeof(row->name));
    }
    free(pids);
    return used;
}

int aw_cpu(uint32_t *ticks, int capacity) {
    natural_t cores = 0;
    processor_info_array_t info = NULL;
    mach_msg_type_number_t length = 0;
    mach_port_t host = mach_host_self();
    kern_return_t result = host_processor_info(host, PROCESSOR_CPU_LOAD_INFO, &cores, &info, &length);
    mach_port_deallocate(mach_task_self(), host);
    if (result != KERN_SUCCESS) return 0;
    if (length <= capacity) memcpy(ticks, info, length * sizeof(integer_t));
    vm_deallocate(mach_task_self(), (vm_address_t)info, length * sizeof(integer_t));
    return length <= capacity ? (int)cores : 0;
}

int aw_memory(uint64_t *available, uint64_t *cached) {
    vm_statistics64_data_t vm = {0};
    mach_msg_type_number_t count = HOST_VM_INFO64_COUNT;
    mach_port_t host = mach_host_self();
    kern_return_t result = host_statistics64(host, HOST_VM_INFO64, (host_info64_t)&vm, &count);
    mach_port_deallocate(mach_task_self(), host);
    if (result != KERN_SUCCESS) return 0;
    *cached = (uint64_t)vm.external_page_count * vm_page_size;
    *available = (uint64_t)vm.free_count * vm_page_size + *cached;
    return 1;
}

// 64-bit interface counters. Exclude loopback and tunnels, which duplicate underlying physical traffic.
int aw_network(uint64_t *rx, uint64_t *tx) {
    *rx = *tx = 0;
    int mib[] = { CTL_NET, PF_ROUTE, 0, 0, NET_RT_IFLIST2, 0 };
    size_t size = 0;
    if (sysctl(mib, 6, NULL, &size, NULL, 0) != 0) return 0;
    char *bytes = malloc(size);
    if (!bytes) return 0;
    if (sysctl(mib, 6, bytes, &size, NULL, 0) != 0) { free(bytes); return 0; }
    for (size_t off = 0; off + sizeof(struct rt_msghdr) <= size;) {
        struct if_msghdr2 *m = (struct if_msghdr2 *)(bytes + off);
        if (!m->ifm_msglen || off + m->ifm_msglen > size) break;
        if (m->ifm_type == RTM_IFINFO2 && m->ifm_msglen >= sizeof(*m) && !(m->ifm_flags & (IFF_LOOPBACK | IFF_POINTOPOINT))) {
            *rx += m->ifm_data.ifi_ibytes;
            *tx += m->ifm_data.ifi_obytes;
        }
        off += m->ifm_msglen;
    }
    free(bytes);
    return 1;
}

int aw_icon(const char *file, void *rgba, int size) {
    @autoreleasepool {
        NSString *path = [NSString stringWithUTF8String:file];
        if (!path) return 0;
        NSRange app = [path rangeOfString:@".app/Contents/MacOS/" options:NSBackwardsSearch];
        if (app.location != NSNotFound) path = [path substringToIndex:app.location + 4];
        NSImage *image = [NSWorkspace.sharedWorkspace iconForFile:path];
        NSRect rect = NSMakeRect(0, 0, size, size);
        CGImageRef cg = [image CGImageForProposedRect:&rect context:nil hints:nil];
        if (!cg) return 0;
        CGColorSpaceRef rgb = CGColorSpaceCreateDeviceRGB();
        CGContextRef ctx = CGBitmapContextCreate(rgba, size, size, 8, size * 4, rgb, kCGImageAlphaPremultipliedLast | kCGBitmapByteOrder32Big);
        CGColorSpaceRelease(rgb);
        if (!ctx) return 0;
        CGContextDrawImage(ctx, CGRectMake(0, 0, size, size), cg);
        CGContextRelease(ctx);
        return 1;
    }
}
