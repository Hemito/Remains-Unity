using System;
using Remains.Networking;
using UnityEngine;

namespace Remains.Editor
{
    internal static class HostHandoffChecks
    {
        public static void Run()
        {
            if(!HandoffRoute.TryAddress("127.0.0.1","::ffff:127.0.0.1",out var loop) || loop!="127.0.0.1" ||
                !HandoffRoute.TryAddress("192.168.1.2","192.168.1.3",out _) ||
                HandoffRoute.TryAddress("192.168.1.2","127.0.0.1",out _) ||
                HandoffRoute.TryAddress("192.168.1.2","192.168.1.255",out _) ||
                HandoffRoute.TryAddress("192.168.1.2","192.168.1.2",out _) ||
                HandoffRoute.TryAddress("192.168.1.2","example.org",out _) ||
                HandoffRoute.TryAddress("192.168.1.2","192.168.1.3:8000",out _) ||
                HandoffRoute.TryAddress("192.168.1.2","192.168.2.3",out _) ||
                HandoffRoute.TryAddress("127.0.0.1","10.0.0.1",out _))
                throw new InvalidOperationException("Неверная проверка адреса при передаче мира.");
            var proof=new HostContinuation {transfer=Guid.NewGuid().ToString("N"),snapshot=new string('a',64)};
            var wrongCopy=proof;wrongCopy.snapshot=new string('b',64);
            var wrongTransfer=proof;wrongTransfer.transfer=Guid.NewGuid().ToString("N");
            if(!HandoffRoute.Matches(proof,proof) || HandoffRoute.Matches(proof,default) ||
                HandoffRoute.Matches(proof,wrongCopy) || HandoffRoute.Matches(proof,wrongTransfer))
                throw new InvalidOperationException("Недостоверное подтверждение продолжения мира.");
            Debug.Log("HandoffRoute PASS: адрес, передача и снимок.");
            if(PlannedHandoff.RetryDelay(true,0,12)!=.5f || PlannedHandoff.RetryDelay(true,4,4)!=2 ||
                PlannedHandoff.RetryDelay(true,5,12)!=0 || PlannedHandoff.RetryDelay(true,2,1)!=0 ||
                PlannedHandoff.RetryDelay(false,0,12)!=0)
                throw new InvalidOperationException("Неверные ограничения повторного подключения к преемнику.");
            Debug.Log("HandoffRetry PASS, ожидание порта, лимит попыток, срок и отмена.");
            var order=new HostVolunteers();
            void Expect(int? expected,Predicate<int> eligible)
            {
                if(order.First(eligible)!=expected)throw new InvalidOperationException("Неверная очередь передачи мира.");
            }
            Expect(null,_=>true);
            order.Consent(9,true);
            order.Consent(7,true);
            order.Consent(9,true);
            Expect(9,_=>true);
            Expect(7,id=>id!=9);
            Expect(null,_=>false);
            order.Consent(9,false);
            order.Consent(9,true);
            Expect(7,_=>true);
            order.Consent(7,false);
            Expect(9,_=>true);
            order.Consent(9,false);
            Expect(null,_=>true);
            Debug.Log("HostVolunteers PASS: согласие, порядок, повтор, недоступная копия, выход и повторное согласие.");
        }
    }
}
