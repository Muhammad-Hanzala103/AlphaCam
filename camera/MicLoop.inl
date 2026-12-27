    // Each slot contains one 20 ms PCM block. Keep at most two blocks queued.
    UINT32 seen=0;
    HANDLE timer=CreateWaitableTimerExW(NULL,NULL,CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,TIMER_ALL_ACCESS);
    if(!timer)timer=CreateWaitableTimerW(NULL,FALSE,NULL);
    if(!timer)return;
    HANDLE waiters[]={m_hStop,timer};
    LARGE_INTEGER start;start.QuadPart=-200000;
    SetWaitableTimer(timer,&start,20,NULL,NULL,FALSE);
    while(WaitForMultipleObjects(2,waiters,FALSE,INFINITE)==WAIT_OBJECT_0+1){
        if(!m_pView && GetTickCount()-m_lastOpenTry>=250){m_lastOpenTry=GetTickCount();OpenSharedMemory();}
        IMediaSample* sample=nullptr;
        if(FAILED(m_pAllocator->GetBuffer(&sample,NULL,NULL,0)))break;
        BYTE* out=nullptr;
        if(SUCCEEDED(sample->GetPointer(&out)) && sample->GetSize()>=2880){
            bool live=false;
            const volatile UINT32* p=(const volatile UINT32*)m_pView;
            if(p && p[0]==0x314d4341 && GetTickCount()-p[2]<150){
                const UINT32 n=p[1];
                MemoryBarrier();
                if(n && n!=seen){
                    if(!seen || n-seen>4)seen=n>1?n-2:0;
                    ++seen;
                    memcpy(out,m_pView+64+(seen%8)*2880,2880);
                    MemoryBarrier();
                    live=p[1]!=0 && p[1]-seen<8;
                }
            }else seen=0;
            if(!live)memset(out,0,2880);
            if(m_width==16){
                for(int i=0;i<960;i++){out[2*i]=out[3*i+1];out[2*i+1]=out[3*i+2];}
            }
            REFERENCE_TIME t=StreamTime();
            if(m_rtLast>=0 && t>=m_rtLast-200000 && t<m_rtLast+800000)t=m_rtLast+200000;
            else if(t<=m_rtLast)t=m_rtLast+1;
            m_rtLast=t;
            REFERENCE_TIME end=t+200000;
            sample->SetActualDataLength(m_width==16?1920:2880);
            sample->SetTime(&t,&end);
            sample->SetSyncPoint(TRUE);sample->SetPreroll(FALSE);
            m_pDownstreamInput->Receive(sample);
        }
        sample->Release();
    }
    CloseHandle(timer);