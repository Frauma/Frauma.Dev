using System;
using UnityEngine.Scripting;

namespace Frauma.Dev {
	/// <include file='../../Docs~/docs.xml' path='docs/member[@name="DevCommandAttribute"]/*'/>
	[RequireAttributeUsages]
	[AttributeUsage(AttributeTargets.Method)]
	public class DevCommandAttribute : PreserveAttribute {
		public string Name { get; }
		public string Description { get; }

		public DevCommandAttribute(string name, string description = "") {
			Name = name;
			Description = description;
		}
	}
}
