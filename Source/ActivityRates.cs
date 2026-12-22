// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Xml;
using System.Globalization;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace CodexSwitch
{
    internal sealed class ActivityRates
    {
        public sealed class Tier { public int size {get;set;} public string type {get;set;} }
        public class Price
        {
            public decimal input {get;set;}
            public decimal output {get;set;}
            public decimal? cache_read {get;set;}
            public decimal? cache_write {get;set;}
            public Tier tier {get;set;}
            public Price[] tiers {get;set;}
        }
        sealed class Model { public Price cost {get;set;} }
        sealed class Provider { public Dictionary<string,Model> models {get;set;} }
        sealed class Catalog { public Provider openai {get;set;} }
        public sealed class Table
        {
            public Dictionary<string,Price> Prices {get;set;}
            public Dictionary<string,decimal> Fx {get;set;}
            public string FxDate {get;set;}
            public DateTime PriceTime {get;set;}
            public DateTime FxTime {get;set;}
        }
        static readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexSwitch","activity-rates.json");
        static Price Standard(decimal i,decimal r,decimal w,decimal o)
        {
            return new Price { input=i,cache_read=r,cache_write=w,output=o,tiers=new[]{new Price { tier=new Tier { type="context",size=272000 },input=i*2,cache_read=r*2,cache_write=w*2,output=o*1.5m }} };
        }
        public Table Rates = new Table {
            Prices=new Dictionary<string,Price> {
                {"gpt-6.3-astra",Standard(8,.4m,10,40)}, {"gpt-6.2-sol",Standard(2,.1m,2.5m,10)},
                {"gpt-6.1-sol",Standard(2,.1m,2.5m,10)}, {"gpt-6.1-terra",Standard(1,.05m,1.25m,5)},
                {"gpt-6-luna",Standard(.1m,.01m,.125m,.5m)}
            }, Fx=new Dictionary<string,decimal>{{"USD",1}}
        };

        public decimal? Cost(string model,long input,long read,long write,long output)
        {
            Price p;
            if (model==null || !Rates.Prices.TryGetValue(model,out p) || input<read+write || Math.Min(Math.Min(input,read),Math.Min(write,output))<0) return null;
            if (p.tiers!=null)
                p=p.tiers.Where(x=>x.tier!=null && x.tier.type=="context" && input>x.tier.size).OrderByDescending(x=>x.tier.size).FirstOrDefault() ?? p;
            if ((read>0 && !p.cache_read.HasValue) || (write>0 && !p.cache_write.HasValue)) return null;
            return ((input-read-write)*p.input+read*p.cache_read.GetValueOrDefault()+write*p.cache_write.GetValueOrDefault()+output*p.output)/1000000m;
        }

        static byte[] Download(string url)
        {
            if (ServicePointManager.SecurityProtocol != (SecurityProtocolType)0) ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(url);
            Uri proxy;
            if(Uri.TryCreate(Environment.GetEnvironmentVariable("HTTPS_PROXY"),UriKind.Absolute,out proxy) && proxy.Scheme=="http" && proxy.UserInfo=="")
                req.Proxy=new WebProxy(proxy);
            req.Timeout=15000; req.ReadWriteTimeout=15000;
            req.AutomaticDecompression=DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var response=req.GetResponse())
            using (var stream=response.GetResponseStream())
            using (var bytes=new MemoryStream())
            {
                var buffer=new byte[32768]; int n;
                while ((n=stream.Read(buffer,0,buffer.Length))>0)
                {
                    if (bytes.Length+n>24000000) throw new InvalidDataException();
                    bytes.Write(buffer,0,n);
                }
                return bytes.ToArray();
            }
        }

        public ActivityRates()
        {
            try
            {
                if (!File.Exists(file)) return;
                var cached=new JavaScriptSerializer().Deserialize<Table>(File.ReadAllText(file));
                if (cached!=null && cached.Prices!=null && cached.Fx!=null && cached.Fx.ContainsKey("USD")) Rates=cached;
            }
            catch (Exception) {}
        }

        public bool Update()
        {
            bool changed=false;
            var json=new JavaScriptSerializer {MaxJsonLength=24000000};
            if ((DateTime.UtcNow-Rates.PriceTime).TotalHours>=6)
            {
                try
                {
                    var models=json.Deserialize<Catalog>(System.Text.Encoding.UTF8.GetString(Download("https://models.dev/api.json"))).openai.models;
                    foreach (var m in models)
                    {
                        var price=m.Value.cost;
                        if (price!=null && price.input>0 && price.output>0) Rates.Prices[m.Key]=price;
                    }
                    Rates.PriceTime=DateTime.UtcNow;
                    changed=true;
                }
                catch (Exception) {}
            }
            if ((DateTime.UtcNow-Rates.FxTime).TotalHours>=6)
            {
                try
                {
                    var xml=new XmlDocument { XmlResolver=null };
                    using (var stream=new MemoryStream(Download("https://www.cbr.ru/scripts/XML_daily.asp")))
                    using (var reader=XmlReader.Create(stream,new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})) xml.Load(reader);
                    var fx=new Dictionary<string,decimal>{{"RUB",1}};
                    foreach (XmlNode row in xml.SelectNodes("/ValCurs/Valute"))
                    {
                        decimal value=decimal.Parse(row["Value"].InnerText.Replace(',','.'),CultureInfo.InvariantCulture);
                        decimal nominal=decimal.Parse(row["Nominal"].InnerText,CultureInfo.InvariantCulture);
                        if (value>0 && nominal>0) fx[row["CharCode"].InnerText]=value/nominal;
                    }
                    var usd=fx["USD"];
                    Rates.Fx=fx.ToDictionary(p=>p.Key,p=>usd/p.Value);
                    Rates.FxDate=xml.DocumentElement.GetAttribute("Date");
                    Rates.FxTime=DateTime.UtcNow;
                    changed=true;
                }
                catch (Exception) {}
            }
            if (changed)
            {
                try { Vault.AtomicWrite(file,System.Text.Encoding.UTF8.GetBytes(json.Serialize(Rates))); }
                catch (Exception) {}
            }
            return changed;
        }
    }
}
